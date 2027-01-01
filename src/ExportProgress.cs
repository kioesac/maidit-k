// SPDX-License-Identifier: GPL-3.0-or-later
// The window during a video export: how far it is, how long it still takes, and a button to cancel it.
using System;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Un4seen.Bass;

public sealed class MajdataExportProgress : Window
{
    private const int Progress = 7;

    private readonly Window editor;
    private readonly ProgressBar bar = new ProgressBar { Height = 16, Width = 320, Margin = new Thickness(0, 8, 0, 0), IsIndeterminate = true };
    private readonly TextBlock text = new TextBlock { Text = MajdataText.Get("ExportPreparing") };
    private readonly Button cancel = new Button { Content = MajdataText.Get("Cancel"), IsCancel = true, Padding = new Thickness(16, 2, 16, 2), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Stopwatch since = new Stopwatch();
    private bool mixing = true, cancelled, over, asking;

    private MajdataExportProgress(Window editor)
    {
        this.editor = Owner = editor;
        Title = (string)editor.GetType().GetMethod("GetLocalizedString").Invoke(null, new object[] { "ExportVideo", "Langs", false });
        StackPanel panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(text);
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        Content = panel;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        cancel.Click += (sender, e) => Cancel();
        Closing += (sender, e) => {
            if (over) return;
            e.Cancel = true;
            // A window cannot close another time while it is closing.
            Dispatcher.BeginInvoke(new Action(Cancel));
        };
    }

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr window, bool enable);

    // Majdata stood still while it mixed the sound. False means that the export was cancelled. An error of the mixing is thrown.
    public static bool Mix(Task mixing, Window editor)
    {
        MajdataExportProgress window = new MajdataExportProgress(editor);
        IntPtr handle = new WindowInteropHelper(editor).Handle;
        window.Show();
        // Nobody may play or close the chart while its sound is mixed.
        EnableWindow(handle, false);
        DispatcherFrame frame = new DispatcherFrame();
        mixing.ContinueWith(task => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        EnableWindow(handle, true);
        window.mixing = false;
        if (window.cancelled || mixing.IsFaulted) window.End();
        else
        {
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += (sender, e) => window.Ask();
            window.Closed += (sender, e) => timer.Stop();
            timer.Start();
        }
        mixing.Wait();
        return !window.cancelled;
    }

    private void Cancel()
    {
        if (over) return;
        cancelled = true;
        cancel.IsEnabled = false;
        // The mixing has no way to stop, so the window closes a few seconds later.
        if (mixing) return;
        over = true;
        Close();
        if (Exporting()) MajdataEditorHooks.Call(editor, "ToggleStop");
    }

    // An export does not play the music, but a play that was started after it does.
    private bool Exporting()
    {
        return (bool)MajdataEditorHooks.Get(editor, "isPlaying") && Bass.BASS_ChannelIsActive((int)MajdataEditorHooks.Get(editor, "bgmStream")) != BASSActive.BASS_ACTIVE_PLAYING;
    }

    // The export is over, and the editor can play again. The viewer keeps its message until then.
    private void End()
    {
        if (over) return;
        over = true;
        Close();
        if (Exporting()) MajdataEditorHooks.Stopped(editor);
    }

    private async void Ask()
    {
        if (asking || over) return;
        asking = true;
        string reply = "";
        try
        {
            using (HttpResponseMessage answer = await MajdataEditorHooks.Client.PostAsync("http://localhost:8013/", new StringContent("{\"control\":" + Progress + "}")))
                reply = await answer.Content.ReadAsStringAsync();
        }
        // The viewer was closed.
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException) { }
        asking = false;
        string[] parts = reply.Trim().Split('/');
        int made, wanted;
        if (parts.Length == 2 && int.TryParse(parts[0], out made) && int.TryParse(parts[1], out wanted)) Show(made, wanted);
        else End();
    }

    private void Show(int made, int wanted)
    {
        if (made == 0) return;
        since.Start();
        bar.IsIndeterminate = false;
        bar.Maximum = wanted;
        bar.Value = made;
        int seconds = (int)Math.Ceiling(since.Elapsed.TotalSeconds * (wanted - made) / made);
        // The first second is too short for a good guess.
        text.Text = since.Elapsed.TotalSeconds < 1 ? made * 100 / wanted + "%" : string.Format(MajdataText.Get("ExportLeft"), made * 100 / wanted, seconds / 60 + ":" + (seconds % 60).ToString("00"));
    }
}
