using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace AudioHub
{
    internal static class Tools
    {
        public static Window Dialog(Window owner, string resource)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                var dialog = (Window)XamlReader.Load(stream);
                dialog.Resources.MergedDictionaries.Add(owner.Resources);
                dialog.MaxHeight = SystemParameters.WorkArea.Height;
                if (owner.IsLoaded) dialog.Owner = owner;
                return dialog;
            }
        }

        public static void OpenWeb(Window owner, string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show(owner, Ui.OpenAddress + uri, "AudioHub"); }
        }

        private static void UseForCalls(Endpoint output, Endpoint input)
        {
            var oldOutput = Outputs.List().FirstOrDefault(o => o.IsCommunications);
            Outputs.Switch(output, true);
            try { Outputs.Switch(input, true); }
            catch
            {
                if (oldOutput != null && Outputs.DefaultId(2) == output.Id) Outputs.Switch(oldOutput, true);
                throw;
            }
        }

        public static Window Calls(Window owner, Endpoint output, Endpoint input)
        {
            var dialog = Dialog(owner, "Calls.xaml");
            ((TextBlock)dialog.FindName("Output")).Text = output?.Name ?? Ui.NoOutputSelected;
            ((TextBlock)dialog.FindName("Input")).Text = input?.Name ?? Ui.NoMicSelected;
            var status = (TextBlock)dialog.FindName("Difference");
            var apply = (Button)dialog.FindName("Apply");
            var keep = (Button)dialog.FindName("Keep");
            bool ready = output != null && input != null;
            bool matches = ready && output.IsCommunications && input.IsCommunications;
            status.Text = !ready ? Ui.CallsNeedPair
                : matches ? Ui.CallsMatch
                : Ui.CallsDiffer;
            apply.IsEnabled = ready;
            if (matches)
            {
                apply.Content = Ui.OpenPhoneLink;
                keep.Visibility = Visibility.Collapsed;
            }
            RoutedEventHandler open = async (s, e) =>
            {
                if (s == apply && !matches)
                {
                    try { UseForCalls(output, input); }
                    catch (Exception)
                    {
                        status.Text = Ui.CallsApplyFailed;
                        return;
                    }
                }
                apply.IsEnabled = keep.IsEnabled = false;
                bool launched = false;
                try { launched = await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-phone:")); }
                catch (Exception) { }
                if (!launched)
                    OpenWeb(owner, "https://support.microsoft.com/" + (Ui.Portuguese ? "pt-br" : "en-us") + "/windows/apps/phonelink/setting-up-calls-in-the-phone-link");
                if (dialog.IsVisible) dialog.Close();
            };
            apply.Click += open;
            keep.Click += open;
            return dialog;
        }
    }
}
