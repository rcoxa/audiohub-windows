using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
                CheckTransfer().GetAwaiter().GetResult();
                CheckMenus();
                CheckViews(args.Contains("--preview"));
                Console.WriteLine("Passed offline transfer, device menu and window tests.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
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
                var calls = Tools.Calls(view, output, input);
                var voice = new VoiceDialog(view, input, phone);
                Check(((Button)calls.FindName("Apply")).IsEnabled, "Calls dialog missing a device.");
                Check(!((Button)voice.View.FindName("Send")).IsEnabled, "Transfer enabled before recording.");
                calls.Close();
                voice.View.Close();
                if (!preview) return;
                ((TextBlock)view.FindName("PhoneName")).Text = phone.Name;
                ((TextBlock)view.FindName("PlaybackName")).Text = output.Name;
                ((TextBlock)view.FindName("MicrophoneName")).Text = input.Name;
                ((TextBlock)view.FindName("ConnectLabel")).Text = "Connect phone";
                ((TextBlock)view.FindName("Message")).Text = "Hear your phone and PC through the same headphones.";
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
