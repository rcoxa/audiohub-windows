using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AudioHub
{
    // All devices and Bluetooth responses in this suite are synthetic.
    internal static class Tests
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length == 3 && args[0] == "--interop")
                {
                    CheckInterop(args[1], args[2]).GetAwaiter().GetResult();
                    Console.WriteLine("Passed C# and Java file protocol round trips.");
                    return 0;
                }
                CheckStartup();
                CheckTransfer().GetAwaiter().GetResult();
                CheckMenus();
                CheckRecovery().GetAwaiter().GetResult();
                CheckRepair().GetAwaiter().GetResult();
                CheckSignal();
                CheckPower();
                CheckLanguages(args.Contains("--preview"));
                Console.WriteLine("Passed offline transfer, device menu, reconnection, repair consent, signal, adapter power and bilingual UI tests.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        private sealed class TestSession : StartupService
        {
            public TestSession(string name) : base(name) { }
            public void Begin() => OnStart(Array.Empty<string>());
            public void Resume() => OnPowerEvent(System.ServiceProcess.PowerBroadcastStatus.ResumeAutomatic);
            public void End() => OnStop();
        }

        private static void CheckStartup()
        {
            var temp = Path.Combine("build", "offer-" + Guid.NewGuid().ToString("N"));
            Check(StartupService.FirstOffer(temp) && !StartupService.FirstOffer(temp), "Repeated startup prompt.");
            Check(BluetoothRepair.RunHelper(new[] { BluetoothRepair.InstallCommand }) != 0, "Missing consent.");
            Check(BluetoothRepair.TicketName("test", null, BluetoothRepair.InstallCommand) !=
                  BluetoothRepair.TicketName("test", null, BluetoothRepair.RemoveCommand), "Ambiguous service consent.");
            Check(!FileLink.Valid("..") && !FileLink.Valid("x/y") && !FileLink.Valid(@"x\y") &&
                FileLink.Valid("ação.txt") && FilesDialog.SafeName("con.txt") == "_con.txt", "Invalid file name policy.");
            var signalName = @"Local\AudioHub.Test." + Guid.NewGuid().ToString("N");
            using (var session = new TestSession(signalName))
            {
                session.Begin();
                try
                {
                    Check(StartupService.TrySignal(out bool wake, signalName) && wake, "Startup signal missing.");
                    Check(StartupService.TrySignal(out wake, signalName) && !wake, "Start notification repeated.");
                    session.Resume();
                    Check(StartupService.TrySignal(out wake, signalName) && wake, "Resume signal missing.");
                }
                finally { session.End(); }
                Check(!StartupService.TrySignal(out _, signalName), "Session still available after stop.");
            }
        }

        private static async Task CheckInterop(string java, string classes)
        {
            const string name = "ação.txt";
            var data = Enumerable.Range(0, 129411).Select(i => (byte)(i % 251)).ToArray();
            for (int step = 0; step < 5; ++step)
            {
                var info = new System.Diagnostics.ProcessStartInfo(java, "-cp \"" + classes + "\" org.audiohub.files.Peer")
                {
                    UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
                };
                using (var process = System.Diagnostics.Process.Start(info))
                using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                {
                    var link = new FileLink(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, stop.Token);
                    if (step == 0)
                    {
                        var files = await link.ListAsync(Array.Empty<string>());
                        Check(files.Length == 2 && files[0].Folder && files[1].Name == name &&
                              files[1].Length == data.Length, "Remote listing mismatch.");
                    }
                    if (step == 1) await link.CreateFolderAsync(new[] { "folder" });
                    if (step == 2) await link.UploadAsync(new[] { "folder", name }, new MemoryStream(data), null);
                    if (step == 3)
                    {
                        var file = new MemoryStream();
                        await link.DownloadAsync(new[] { name }, file, null);
                        Check(data.SequenceEqual(file.ToArray()), "Downloaded bytes differ.");
                    }
                    if (step == 4)
                    {
                        bool refused = false;
                        try { await link.UploadAsync(new[] { name }, new MemoryStream(data), null); }
                        catch (InvalidOperationException e) { refused = e.Message == Ui.FileExists; }
                        Check(refused, "Duplicate file was not refused.");
                    }
                    process.StandardInput.Close();
                    Check(process.WaitForExit(4000) && process.ExitCode == 0, "Java peer failed.");
                }
            }
        }

        private sealed class FakePlayback : IPlayback
        {
            public bool Opened { get; private set; }
            public int Attempts;
            public Phone Last;
            public Exception Failure;
            public event Action Lost;
            public Task ConnectAsync(Phone phone, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                Attempts++;
                if (Failure != null) throw Failure;
                Last = phone;
                Opened = true;
                return Task.CompletedTask;
            }
            public void Drop() { Opened = false; Lost?.Invoke(); }
            public void Dispose() { Opened = false; }
        }

        private static async Task CheckRecovery()
        {
            long tick = 0;
            var first = new Phone("old", "Phone", Guid.NewGuid());
            var fresh = new Phone("new", first.Name, first.Container);
            var other = new Phone("other", first.Name, Guid.NewGuid());
            var available = new[] { first };
            var fake = new FakePlayback();
            using (var link = new Connection(fake, _ => Task.FromResult(available), () => tick))
            {
                await link.StartAsync(first);
                Check(link.Live && fake.Last == first, "Initial link failed.");
                fake.Drop();
                Check(link.State == Phase.Waiting && link.Remaining == 2, "Loss did not schedule a retry.");
                available = new[] { other };
                tick += 2000;
                await link.PollAsync();
                Check(fake.Attempts == 1 && link.Remaining == 5 && link.Error != null, "Wrong phone or retry delay.");
                available = new[] { other, fresh };
                tick += 5000;
                await link.PollAsync();
                Check(link.Live && fake.Last == fresh && link.Error == null, "Failed to renew the device handle.");
                fake.Drop();
                await link.RetryNowAsync();
                Check(link.Live && fake.Attempts == 3, "Immediate retry failed.");
                fake.Drop();
                link.Stop();
                tick += 120000;
                await link.PollAsync();
                Check(link.State == Phase.Idle && fake.Attempts == 3, "Manual stop triggered a retry.");
                fake.Failure = new TimeoutException();
                await link.StartAsync(fresh);
                Check(link.State == Phase.Waiting && link.Error == Ui.ConnectionTimeout, "Missing timeout.");
                await link.RetryNowAsync();
                Check(link.State == Phase.Idle && link.Error != null, "Manual failure was hidden.");
                fake.Failure = new UnauthorizedAccessException();
                await link.StartAsync(fresh);
                Check(link.State == Phase.Idle && link.Error == Ui.Denied, "Access denial was retried.");
                fake.Failure = null;
                link.SetAutoRetry(false);
                await link.StartAsync(fresh);
                int before = fake.Attempts;
                await link.RetryNowAsync();
                Check(link.Live && fake.Attempts == before + 1 && fake.Last == fresh, "Live restart failed.");
                var reopen = link.RetryNowAsync();
                link.Stop();
                await reopen;
                Check(link.State == Phase.Idle && fake.Attempts == before + 1, "Cancel during teardown was ignored.");
                await link.StartAsync(fresh);
                fake.Drop();
                Check(link.State == Phase.Idle && link.Error == Ui.ConnectionDropped, "Auto retry opt-out ignored.");
            }

            var delayed = new TaskCompletionSource<Phone[]>();
            using (var link = new Connection(fake, _ => delayed.Task))
            {
                var setup = link.StartAsync(first);
                link.Stop();
                delayed.SetResult(new[] { first });
                await setup;
                Check(!link.Live && link.State == Phase.Idle, "Late discovery revived a canceled request.");
            }
            using (var cancel = new CancellationTokenSource())
            {
                var operation = new TaskCompletionSource<int>();
                var setup = Bounded.Wait(operation.Task, cancel.Token);
                cancel.Cancel();
                Check(await Task.WhenAny(setup, Task.Delay(1000)) == setup, "Unresponsive driver blocked cancellation.");
                try { await setup; throw new Exception("Missing cancellation."); }
                catch (OperationCanceledException) { }
                operation.SetResult(0);
            }
        }

        private static async Task CheckRepair()
        {
            var phone = new Phone("original", "Phone", Guid.NewGuid());
            var replacement = new Phone("new", "Phone", phone.Container);
            var other = new Phone("other", "Phone", Guid.NewGuid());
            var available = new[] { phone };
            var fake = new FakePlayback { Failure = new TimeoutException() };
            int restarts = 0;
            Func<Task<RepairResult>> repair = () => { restarts++; return Task.FromResult(RepairResult.Success); };
            using (var link = new Connection(fake, _ => Task.FromResult(available)))
            {
                await link.RepairAsync(() => true, repair);
                Check(restarts == 0 && !link.CanRepair, "Repair available before choosing a target.");
                await link.StartAsync(phone);
                Check(link.CanRepair && restarts == 0, "Repair missing during retry or started without consent.");
                await link.RetryNowAsync();
                Check(link.State == Phase.Idle && link.CanRepair && restarts == 0, "Final failure did not offer repair.");
                await link.RepairAsync(() => false, repair);
                Check(restarts == 0 && fake.Attempts == 2 && link.Error == Ui.ConnectionTimeout, "Decline changed the link.");
                await link.RepairAsync(() => true, () => Task.FromResult(RepairResult.Canceled));
                Check(link.Error == Ui.RepairCanceled && link.CanRepair && fake.Attempts == 2, "Elevation denied.");
                await link.RepairAsync(() => true, () => Task.FromResult(RepairResult.Failed));
                Check(link.Error == Ui.RepairFailed && link.CanRepair && fake.Attempts == 2, "Service failure hidden.");
                available = new[] { other, replacement };
                fake.Failure = null;
                await link.RepairAsync(() => true, repair);
                Check(restarts == 1 && fake.Attempts == 3 && link.Live && fake.Last == replacement, "Wrong repair target.");
                await link.RepairAsync(() => false, repair);
                Check(link.Live && restarts == 1, "Decline interrupted playback.");
                await link.RepairAsync(() => true, () => Task.FromResult(RepairResult.Canceled));
                Check(link.Live && fake.Attempts == 3, "Canceled elevation interrupted playback.");
                var finish = new TaskCompletionSource<RepairResult>();
                var inProgress = link.RepairAsync(() => true, () => finish.Task);
                Check(link.State == Phase.Repairing && !link.CanRepair, "Repair did not protect against double clicks.");
                await link.RepairAsync(() => true, repair);
                link.Stop();
                finish.SetResult(RepairResult.Success);
                await inProgress;
                Check(fake.Attempts == 3 && !link.Live && restarts == 1, "Closed application reconnected.");
            }
            Check(BluetoothRepair.RunHelper(new[] { BluetoothRepair.Command }) != 0, "Missing ticket accepted.");
            Check(BluetoothRepair.RunHelper(new[] { BluetoothRepair.Command, "invalid" }) != 0, "Bad ticket accepted.");
        }

        private static void CheckSignal()
        {
            Check(PhoneSignal.Matches("Microphone (Phone A2DP SNK)", "Phone"), "Missing phone session.");
            Check(PhoneSignal.Matches("Phone A2DP SNK", "phone"), "Case-sensitive match.");
            Check(!PhoneSignal.Matches("Microphone (Other Phone A2DP SNK)", "Phone"), "Matched another device.");
            Check(!PhoneSignal.Matches("Phone", "Phone"), "Matched a desktop app.");
            Check(PhoneSignal.Classify(true, 5000, 0) == Signal.Muted, "Mute ignored.");
            Check(PhoneSignal.Classify(false, 0, -1) == Signal.Unknown, "Initial silence misclassified.");
            Check(PhoneSignal.Classify(false, 2000, 50) == Signal.Playing, "Missing peak.");
            Check(PhoneSignal.Classify(false, 10000, 3000) == Signal.Quiet, "Old peak retained.");
        }

        private static void CheckPower()
        {
            const string id = "radio";
            Check(BluetoothPower.Matches(id, "RADIO_0", true), "Power setting not found.");
            Check(!BluetoothPower.Matches(id, "radio-extra_0", true) &&
                  !BluetoothPower.Matches(id, "radio_0", false) &&
                  !BluetoothPower.Matches(id, "hub_0", true), "Matched a different device.");
            Check(BluetoothRepair.TicketName("one", id) == BluetoothRepair.TicketName("one", "RADIO") &&
                  BluetoothRepair.TicketName("one", id) != BluetoothRepair.TicketName("one", "other") &&
                  BluetoothRepair.TicketName("one", id) != BluetoothRepair.TicketName("two", id) &&
                  BluetoothRepair.TicketName("one", id) != BluetoothRepair.TicketName("one", null), "Consent is ambiguous.");
            Check(BluetoothRepair.RunHelper(new[] { BluetoothRepair.PowerCommand, "invalid" }) != 0, "Invalid request accepted.");
            int reads = 0, writes = 0;
            PowerSaving state = PowerSaving.Enabled;
            Func<string, bool?, PowerSaving> setting = (adapter, write) =>
            {
                Check(adapter == id, "Touched an unapproved adapter.");
                if (!write.HasValue) { reads++; return state; }
                writes++;
                var original = state;
                state = write.Value ? PowerSaving.Enabled : PowerSaving.Disabled;
                return original;
            };
            Func<string, bool> consent = adapter => adapter == id;
            var ids = new[] { "other", id };
            Check(BluetoothPower.Apply(new[] { "other" }, consent, setting) == RepairResult.Unavailable && reads == 0, "Adapter removed.");
            Check(BluetoothPower.Apply(ids, consent, setting) == RepairResult.Success && reads == 2 && writes == 1, "Missing verification.");
            Check(BluetoothPower.Apply(ids, consent, setting) == RepairResult.Success && writes == 1, "Unnecessary write.");
            Check(BluetoothPower.Apply(ids, consent, setting, true) == RepairResult.Success && writes == 2 && state == PowerSaving.Enabled, "Restore failed.");
            Check(BluetoothRepair.TicketName("one", id, BluetoothRepair.EnableCommand) != BluetoothRepair.TicketName("one", id), "Wrong consent direction.");
            state = PowerSaving.Unsupported;
            Check(BluetoothPower.Apply(ids, consent, setting) == RepairResult.Unavailable && writes == 2, "Unsupported driver changed.");
            Check(BluetoothPower.Apply(ids, consent, (adapter, write) => PowerSaving.Enabled) == RepairResult.Failed, "Unverified change reported.");
        }

        private static void CheckPowerDialog(Window owner)
        {
            var dialog = new PowerDialog(owner);
            var apply = (Button)dialog.View.FindName("DisablePower");
            var status = (TextBlock)dialog.View.FindName("PowerStatus");
            var picker = (ComboBox)dialog.View.FindName("Radios");
            Check(dialog.View.Title == Ui.PowerTitle && apply.Content.ToString() == Ui.DisablePower, "Power dialog language mismatch.");
            dialog.Present(Array.Empty<LocalRadio>());
            Check(!apply.IsEnabled && status.Text == Ui.NoRadio, "Missing adapter not handled.");
            var first = new LocalRadio("a", "Bluetooth", PowerSaving.Unsupported);
            var second = new LocalRadio("b", "Bluetooth", PowerSaving.Enabled);
            dialog.Present(new[] { first, second });
            Check(!apply.IsEnabled && picker.SelectedIndex == -1, "Multiple radios must require a selection.");
            picker.SelectedIndex = 0;
            Check(!apply.IsEnabled && status.Text == Ui.PowerUnsupported, "Unsupported adapter can be changed.");
            picker.SelectedIndex = 1;
            int requests = 0;
            Func<string, Task<RepairResult>> change = id =>
            {
                requests++;
                return Task.FromResult(id == "b" ? RepairResult.Success : RepairResult.Failed);
            };
            dialog.ChangeAsync(_ => false, change).GetAwaiter().GetResult();
            Check(apply.IsEnabled && requests == 0 && status.Text == Ui.PowerOn, "Declining changed the setting.");
            dialog.ChangeAsync(_ => true, _ => Task.FromResult(RepairResult.Canceled)).GetAwaiter().GetResult();
            Check(apply.IsEnabled && status.Text == Ui.PowerCanceled && second.State == PowerSaving.Enabled, "Elevation denial ignored.");
            dialog.ChangeAsync(r => r == second, change).GetAwaiter().GetResult();
            Check(!apply.IsEnabled && requests == 1 && status.Text == Ui.PowerOff, "Power confirmation failed.");
            dialog.ChangeAsync(_ => true, change).GetAwaiter().GetResult();
            Check(requests == 1, "Already disabled setting changed.");
            var enable = (Button)dialog.View.FindName("EnablePower");
            Check(enable.IsEnabled && enable.Content.ToString() == Ui.EnablePower, "Restore hidden.");
            dialog.ChangeAsync(_ => false, change, true).GetAwaiter().GetResult();
            Check(requests == 1 && status.Text == Ui.PowerOff, "Restored without confirmation.");
            dialog.ChangeAsync(_ => true, change, true).GetAwaiter().GetResult();
            Check(requests == 2 && apply.IsEnabled && status.Text == Ui.PowerOn, "Restore status not refreshed.");
            var restricted = new LocalRadio("restricted", "Bluetooth", PowerSaving.NeedsAdmin);
            dialog.Present(new[] { restricted });
            Check(apply.IsEnabled && status.Text == Ui.PowerAdmin, "Permission state hidden.");
            dialog.ChangeAsync(_ => true, _ => Task.FromResult(RepairResult.Unavailable)).GetAwaiter().GetResult();
            Check(!apply.IsEnabled && status.Text == Ui.PowerMissing, "Missing adapter not reported.");
            dialog.View.Close();
        }

        private static void CheckLanguages(bool preview)
        {
            var path = Path.GetFullPath(Path.Combine("build", "test-language.txt"));
            Check(Ui.IsPortuguese(Language.Automatic, new CultureInfo("pt-BR")), "Brazilian Portuguese not detected.");
            Check(Ui.IsPortuguese(Language.Automatic, new CultureInfo("pt-PT")), "Portuguese not detected.");
            Check(!Ui.IsPortuguese(Language.Automatic, new CultureInfo("de-DE")), "Fallback should be English.");
            Check(!Ui.IsPortuguese(Language.English, new CultureInfo("pt-BR")), "Manual selection ignored.");
            var fake = new FakePlayback();
            var phone = new Phone("source", "Phone", Guid.NewGuid());
            var link = new Connection(fake, _ => Task.FromResult(new[] { phone }));
            using (var hub = new Hub(link))
            {
                link.StartAsync(phone).GetAwaiter().GetResult();
                foreach (var language in new[] { Language.Portuguese, Language.English })
                {
                    Check(Ui.Select(language, path), "Preference could not be written.");
                    Ui.Load(path);
                    Check(Ui.Mode == language, "Language preference did not survive a restart.");
                    hub.ApplyLanguage();
                    Check(hub.Live && fake.Attempts == 1, "Language change interrupted the phone.");
                    Check(((TextBlock)hub.View.FindName("ConnectLabel")).Text == Ui.Disconnect, "Incorrect button text.");
                    Check(((CheckBox)hub.View.FindName("AutoRetry")).Content.ToString() == Ui.AutoRetry, "Stale XAML resource.");
                    Check(((Button)hub.View.FindName("Repair")).Visibility == Visibility.Visible, "Silent connection repair missing.");
                    Check(((Button)hub.View.FindName("Repair")).ToolTip.ToString() == Ui.RepairHint, "Stale repair language.");
                    Check(((Button)hub.View.FindName("Power")).ToolTip.ToString() == Ui.PowerTitle, "Stale power language.");
                    CheckPowerDialog(hub.View);
                    CheckViews(preview && language == Language.English);
                }
                fake.Drop();
                Check(((Button)hub.View.FindName("Repair")).Visibility == Visibility.Visible, "Repair option hidden after loss.");
                Check(((Button)hub.View.FindName("RetryNow")).Visibility == Visibility.Visible, "Retry control hidden.");
                Check(((TextBlock)hub.View.FindName("Message")).Text.Contains("Retrying"), "Countdown missing.");
                Ui.Select(Language.Portuguese, path);
                hub.ApplyLanguage();
                Check(((TextBlock)hub.View.FindName("Message")).Text.Contains("Nova tentativa"), "Retry not translated.");
                Check(Ui.Select(Language.Automatic, path), "Failed to restore automatic mode.");
                Ui.Load(path);
                Check(Ui.Mode == Language.Automatic, "Automatic mode was lost.");
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static int Length(byte[] bytes, int start) => 256 * bytes[start] + bytes[start + 1];

        private static async Task CheckTransfer()
        {
            var expected = Enumerable.Range(0, 1300).Select(i => (byte)i).ToArray();
            var received = new List<byte>();
            int chunks = 0;
            var client = new ObjectPush(packet =>
            {
                Check(Length(packet, 1) == packet.Length, "Invalid OBEX length.");
                if (packet[0] == 0x80)
                    return Task.FromResult(new byte[] { 0xA0, 0, 7, 0x10, 0, 1, 0 });
                if (packet[0] == 0x81)
                    return Task.FromResult(new byte[] { 0xA0, 0, 3 });
                Check(packet.Length <= 256, "Packet exceeds negotiated size.");
                bool last = packet[0] == 0x82;
                int i = 3;
                if (chunks++ == 0)
                {
                    Check(packet[i] == 1, "Missing file name.");
                    i += Length(packet, i + 1);
                    Check(packet[i] == 0x42, "Missing MIME type.");
                    i += Length(packet, i + 1);
                    Check(packet[i] == 0xC3 && Length(packet, i + 3) == expected.Length, "Wrong object size.");
                    i += 5;
                }
                Check(packet[i] == (last ? 0x49 : 0x48), "Unexpected body header.");
                Check(Length(packet, i + 1) == packet.Length - i, "Incorrect body length.");
                received.AddRange(packet.Skip(i + 3));
                Check(last == (received.Count == expected.Length), "Incorrect final packet flag.");
                return Task.FromResult(new byte[] { last ? (byte)0xA0 : (byte)0x90, 0, 3 });
            });
            await client.ConnectAsync();
            await client.PutAsync(expected, null);
            await client.DisconnectAsync();
            Check(chunks > 1 && expected.SequenceEqual(received), "Reassembled data mismatch.");
            var denied = new ObjectPush(_ => Task.FromResult(new byte[] { 0xC3, 0, 3 }));
            try { await denied.ConnectAsync(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("A refused connection was accepted.");
        }

        private static void CheckMenus()
        {
            foreach (var flow in new[] { Flow.Render, Flow.Capture })
            {
                var first = new Endpoint("first", "Headset", flow, true, false);
                var second = new Endpoint("second", "Headset", flow, false, true);
                Endpoint chosen = null;
                var menu = SoundPanel.DeviceMenu(new[] { first, second }, d => chosen = d);
                var items = menu.Items.Cast<MenuItem>().ToArray();
                Check(items.Length == 2 && items[0].IsChecked && !items[1].IsChecked, "Invalid menu state.");
                Check(items.Select(i => ((TextBlock)i.Header).Text).Distinct().Count() == 2, "Duplicate labels.");
                items[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(chosen == second, "Selection resolved to the wrong device.");
            }
            Check(SoundPanel.DeviceMenu(Array.Empty<Endpoint>(), _ => { }).Items.Count == 0, "Expected an empty menu.");
        }

        private static void CheckViews(bool preview)
        {
            // Keep the window off screen. Showing it would trigger real device enumeration.
            using (var hub = new Hub())
            {
                var view = hub.View;
                var input = new Endpoint("demo-input", "Headset microphone", Flow.Capture, true, true);
                var output = new Endpoint("demo-output", "USB headphones", Flow.Render, true, true);
                var phone = new Phone("demo-phone", "Android phone", null);
                var files = new FilesDialog(view, phone);
                Check(files.View.Title == Ui.FilesTitle && ((Button)files.View.FindName("Browse")).IsEnabled, "File browser missing.");
                Check(!((Button)files.View.FindName("Upload")).IsEnabled, "Writing enabled before browsing.");
                files.View.Close();
                Check(((Button)view.FindName("Service")).ToolTip.ToString() == Ui.Service, "Stale service language.");
                var calls = Tools.Calls(view, output, input);
                var voice = new VoiceDialog(view, input, phone);
                Check(voice.View.Title == Ui.RecordTitle && calls.Title == Ui.CallsTitle, "Dialog language mismatch.");
                Check(((Button)voice.View.FindName("MainAction")).Content.ToString() == Ui.StartRecording, "Stale recorder language.");
                Check(voice.View.FindName("Discard") != null, "Missing discard button.");
                Check(((Button)calls.FindName("Apply")).IsEnabled, "Calls dialog missing a device.");
                Check(!((Button)voice.View.FindName("Send")).IsEnabled, "Transfer enabled before recording.");
                calls.Close();
                voice.View.Close();
                if (!preview) return;
                ((TextBlock)view.FindName("PhoneName")).Text = phone.Name;
                ((TextBlock)view.FindName("PlaybackName")).Text = output.Name;
                ((TextBlock)view.FindName("MicrophoneName")).Text = input.Name;
                ((TextBlock)view.FindName("ConnectLabel")).Text = Ui.Connect;
                ((TextBlock)view.FindName("Message")).Text = Ui.ListenTogether;
                ((Slider)view.FindName("Level")).Value = 60;
                ((TextBlock)view.FindName("Percent")).Text = "60%";
                RenderPreview(view);
            }
        }

        private static void RenderPreview(Window window)
        {
            var content = (FrameworkElement)window.Content;
            var width = window.Width - 16;
            content.Measure(new Size(width, double.PositiveInfinity));
            var size = new Size(width, Math.Ceiling(content.DesiredSize.Height));
            content.Arrange(new Rect(size));
            content.UpdateLayout();
            var frame = new DrawingVisual();
            using (var context = frame.RenderOpen())
            {
                context.DrawRectangle(window.Background, null, new Rect(size));
                context.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None }, null, new Rect(size));
            }
            var picture = new RenderTargetBitmap((int)width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
            picture.Render(frame);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            Directory.CreateDirectory("docs");
            using (var file = File.Create("docs/preview.png")) png.Save(file);
        }
    }
}
