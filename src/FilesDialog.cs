using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace AudioHub
{
    internal sealed class FilesDialog
    {
        public Window View { get; }
        private readonly Phone phone;
        private readonly ListView entries;
        private readonly TextBox folder;
        private readonly TextBlock status;
        private CancellationTokenSource pending;
        private string[] path = Array.Empty<string>();
        private bool connected, closed;
        private RemoteEntry Item => entries.SelectedItem as RemoteEntry;
        private Button Button(string key) => (Button)View.FindName(key);
        private TextBlock Label(string key) => (TextBlock)View.FindName(key);
        private string[] Child(string name) => path.Concat(new[] { name }).ToArray();

        public FilesDialog(Window owner, Phone source)
        {
            View = Tools.Dialog(owner, "Files.xaml");
            View.MaxWidth = SystemParameters.WorkArea.Width;
            phone = source;
            entries = (ListView)View.FindName("Entries");
            folder = (TextBox)View.FindName("FolderName");
            status = Label("Status");
            Label("Phone").Text = phone?.Name ?? Ui.FilesTitle;
            Label("Help").Text = Ui.FilesHelp;
            status.Text = phone == null ? Ui.ChoosePhoneBeforeRecord : Ui.FilesScope;
            var columns = ((GridView)entries.View).Columns;
            columns[0].Header = Ui.EntryName;
            columns[1].Header = Ui.EntryType;
            columns[2].Header = Ui.EntrySize;
            Button("Up").ToolTip = Ui.Up;
            Button("NewFolder").Content = Ui.NewFolder;
            Button("OpenFolder").Content = Ui.OpenFolder;
            Button("Upload").Content = Ui.Upload;
            Button("Download").Content = Ui.Download;
            Button("CancelFile").Content = Ui.Cancel;
            Button("Wizard").Content = Ui.Wizard;
            Button("Wizard").ToolTip = Ui.WizardHint;
            folder.ToolTip = Ui.FolderName;
            System.Windows.Automation.AutomationProperties.SetName(folder, Ui.FolderName);
            Button("Wizard").Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "fsquirt.exe")) { UseShellExecute = true }); }
                catch (Exception) { status.Text = Ui.WizardHint; }
            };
            Button("CancelFile").Click += (s, e) => pending?.Cancel();
            Button("Browse").Click += async (s, e) => await LoadAsync(connected ? path : Array.Empty<string>());
            Button("Up").Click += async (s, e) => await LoadAsync(path.Take(path.Length - 1).ToArray());
            Button("OpenFolder").Click += async (s, e) => await OpenAsync();
            Button("Upload").Click += async (s, e) => await UploadAsync();
            Button("Download").Click += async (s, e) => await DownloadAsync();
            Button("NewFolder").Click += async (s, e) => await CreateFolderAsync();
            folder.TextChanged += (s, e) => Draw();
            entries.SelectionChanged += (s, e) => Draw();
            entries.MouseDoubleClick += async (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(entries, e.OriginalSource as DependencyObject) is ListViewItem) await OpenAsync();
            };
            entries.KeyDown += async (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; await OpenAsync(); }
                else if (e.Key == Key.Back && path.Length > 0) { e.Handled = true; await LoadAsync(path.Take(path.Length - 1).ToArray()); }
            };
            View.Closed += (s, e) => { closed = true; pending?.Cancel(); };
            Draw();
        }

        private void Draw()
        {
            bool idle = pending == null;
            bool ready = connected && idle;
            Button("Browse").Content = connected ? Ui.PowerRefresh : Ui.Browse;
            Button("Browse").IsEnabled = idle && phone != null;
            Button("Wizard").IsEnabled = idle;
            Button("Up").IsEnabled = ready && path.Length > 0;
            Button("Upload").IsEnabled = ready;
            Button("Download").IsEnabled = ready && Item != null && !Item.Folder;
            Button("OpenFolder").IsEnabled = ready && Item != null && Item.Folder;
            Button("NewFolder").IsEnabled = ready && FileLink.Valid(folder.Text.Trim());
            Button("CancelFile").Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
            folder.IsEnabled = ready;
            entries.IsEnabled = ready;
            Label("Current").Text = Ui.Shared + " / " + string.Join(" / ", path);
            Label("Current").ToolTip = Label("Current").Text;
            Label("Empty").Text = entries.Items.Count > 0 ? "" : !idle ? Ui.Working :
                connected ? Ui.EmptyFolder : Ui.EnableFiles;
        }

        private async Task<bool> RunAsync(Func<FileLink, Task> work, string success)
        {
            if (pending != null || closed || phone == null) return false;
            using (var stop = pending = new CancellationTokenSource())
            {
                Draw();
                status.Text = Ui.Working;
                try
                {
                    stop.CancelAfter(TimeSpan.FromSeconds(25));
                    await Task.Run(() => FileLink.RunAsync(phone, stop.Token, async link =>
                    {
                        stop.CancelAfter(TimeSpan.FromMinutes(2));
                        await work(link);
                    }));
                    if (!closed) status.Text = success;
                    return !closed;
                }
                catch (Exception ex)
                {
                    if (!closed) status.Text = stop.IsCancellationRequested ? Ui.TransferCanceled :
                        ex is InvalidOperationException ? ex.Message : Ui.FilesFailed;
                    return false;
                }
                finally { pending = null; if (!closed) Draw(); }
            }
        }

        private IProgress<long> Progress()
        {
            // Capture on the UI thread so updates never touch WPF from the socket thread.
            return new Progress<long>(n =>
            {
                if (closed || pending == null) return;
                pending.CancelAfter(TimeSpan.FromMinutes(2));
                status.Text = string.Format(Ui.BytesTransferred, n);
            });
        }

        private async Task LoadAsync(string[] destination, string success = null)
        {
            RemoteEntry[] items = null;
            if (!await RunAsync(async link => { items = await link.ListAsync(destination); }, success ?? Ui.FolderReady)) return;
            connected = true;
            path = destination;
            entries.ItemsSource = items;
            folder.Clear();
            Draw();
        }

        private Task OpenAsync()
        {
            if (pending != null || Item == null || closed) return Task.CompletedTask;
            return Item.Folder ? LoadAsync(Child(Item.Name)) : DownloadAsync();
        }

        private bool Confirm(string action, string name) =>
            MessageBox.Show(View, string.Format(action, name, phone.Name, Label("Current").Text),
                Ui.ConfirmTransfer, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        private async Task CreateFolderAsync()
        {
            var name = folder.Text.Trim();
            if (!FileLink.Valid(name) || !Confirm(Ui.ConfirmFolder, name)) return;
            var destination = Child(name);
            if (await RunAsync(link => link.CreateFolderAsync(destination), Ui.Created))
                await LoadAsync(path, Ui.Created);
        }

        private async Task UploadAsync()
        {
            var select = new OpenFileDialog { Title = Ui.Upload, Multiselect = false, CheckFileExists = true };
            if (select.ShowDialog(View) != true) return;
            var name = Path.GetFileName(select.FileName);
            if (!FileLink.Valid(name) || !Confirm(Ui.ConfirmUpload, name)) return;
            var destination = Child(name);
            string source = select.FileName;
            var progress = Progress();
            if (await RunAsync(async link =>
            {
                using (var file = File.OpenRead(source)) await link.UploadAsync(destination, file, progress);
            }, Ui.Sent)) await LoadAsync(path, Ui.Sent);
        }

        private async Task DownloadAsync()
        {
            var item = Item;
            if (item == null || item.Folder || !FileLink.Valid(item.Name)) return;
            var save = new SaveFileDialog { Title = Ui.Download, FileName = SafeName(item.Name), OverwritePrompt = false };
            while (true)
            {
                if (save.ShowDialog(View) != true) return;
                if (!File.Exists(save.FileName)) break;
                MessageBox.Show(View, Ui.FileExists, Ui.FilesTitle);
            }
            string target = save.FileName;
            string temporary = Path.Combine(Path.GetDirectoryName(target), Guid.NewGuid().ToString("N") + ".part");
            var source = Child(item.Name);
            var progress = Progress();
            await RunAsync(async link =>
            {
                bool own = false;
                try
                {
                    using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        own = true;
                        await link.DownloadAsync(source, file, progress);
                    }
                    File.Move(temporary, target);
                    own = false;
                }
                finally { if (own) File.Delete(temporary); }
            }, Ui.SavedFile);
        }

        internal static string SafeName(string name)
        {
            var text = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).TrimEnd(' ', '.');
            if (text.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(text,
                @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                text = "_" + text;
            return text;
        }
    }
}
