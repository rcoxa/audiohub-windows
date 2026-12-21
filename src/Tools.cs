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
            catch (Exception) { MessageBox.Show(owner, "Open this address in your browser — " + uri, "AudioHub"); }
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
            ((TextBlock)dialog.FindName("Output")).Text = output?.Name ?? "No output selected";
            ((TextBlock)dialog.FindName("Input")).Text = input?.Name ?? "No microphone selected";
            var status = (TextBlock)dialog.FindName("Difference");
            var apply = (Button)dialog.FindName("Apply");
            var keep = (Button)dialog.FindName("Keep");
            bool ready = output != null && input != null;
            bool matches = ready && output.IsCommunications && input.IsCommunications;
            status.Text = !ready ? "Connect an output device and a microphone to use them for calls."
                : matches ? "Windows already uses these devices for calls."
                : "Windows uses different devices for calls. You can switch to the devices shown above.";
            apply.IsEnabled = ready;
            if (matches)
            {
                apply.Content = "Open Phone Link";
                keep.Visibility = Visibility.Collapsed;
            }
            RoutedEventHandler open = async (s, e) =>
            {
                if (s == apply && !matches)
                {
                    try { UseForCalls(output, input); }
                    catch (Exception)
                    {
                        status.Text = "Could not apply these devices. Check Windows Sound settings.";
                        return;
                    }
                }
                apply.IsEnabled = keep.IsEnabled = false;
                bool launched = false;
                try { launched = await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-phone:")); }
                catch (Exception) { }
                if (!launched)
                    OpenWeb(owner, "https://support.microsoft.com/en-us/windows/apps/phonelink/setting-up-calls-in-the-phone-link");
                if (dialog.IsVisible) dialog.Close();
            };
            apply.Click += open;
            keep.Click += open;
            return dialog;
        }
    }
}
