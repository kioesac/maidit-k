// SPDX-License-Identifier: GPL-3.0-or-later
// The window before a video export, which can also export only a part of the song.
using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Un4seen.Bass;

public static class MajdataExportRange
{
    // In seconds of the song, added to the next request. 0 and 0 is the whole song.
    public static float From, To;

    public static void Reset() { From = To = 0; }

    // Seconds, or minutes and seconds such as 1:05.5. An empty text is 0, and a wrong one is NaN.
    public static double Seconds(string text)
    {
        text = text.Trim().Replace(',', '.');
        if (text == "") return 0;
        string[] parts = text.Split(':');
        double total = 0, number;
        foreach (string part in parts)
        {
            if (parts.Length > 2 || !double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)) return double.NaN;
            total = total * 60 + number;
        }
        return total;
    }

    // Returns what is wrong with a part, or null.
    public static string Problem(double from, double to, bool hasEnd, double length)
    {
        if (!(from < length)) return string.Format(MajdataText.Get("ExportStartWrong"), (int)length / 60 + ":" + ((int)length % 60).ToString("00"));
        return hasEnd && !(to > from) ? MajdataText.Get("ExportEndWrong") : null;
    }

    private static TextBox AddRow(Panel panel, string label)
    {
        TextBox box = new TextBox { Width = 90, VerticalContentAlignment = VerticalAlignment.Center };
        StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(new Label { Content = MajdataText.Get(label), Width = 90, Padding = new Thickness(0, 3, 0, 3), Target = box });
        row.Children.Add(box);
        panel.Children.Add(row);
        return box;
    }

    // False means that the export was cancelled.
    public static bool Ask(Window editor)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = editor.GetType();
        // During a play this menu only pauses.
        if ((bool)type.GetField("isPlaying", Any).GetValue(editor)) return true;
        Func<string, string> text = key => (string)type.GetMethod("GetLocalizedString", Any).Invoke(null, new object[] { key, "Langs", false });
        int music = (int)type.GetField("bgmStream", Any).GetValue(editor);
        double length = Bass.BASS_ChannelBytes2Seconds(music, Bass.BASS_ChannelGetLength(music));

        StackPanel panel = new StackPanel { Margin = new Thickness(16), MaxWidth = 380 };
        // Its last line speaks of an OK button.
        string note = text("AskRender").TrimEnd();
        panel.Children.Add(new TextBlock { Text = note.Substring(0, note.LastIndexOf('\n')).TrimEnd(), TextWrapping = TextWrapping.Wrap });
        TextBox start = AddRow(panel, "ExportStart"), end = AddRow(panel, "ExportEnd");
        panel.Children.Add(new TextBlock { Text = MajdataText.Get("ExportHint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.7 });
        TextBlock problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = Brushes.Firebrick, Visibility = Visibility.Collapsed };
        panel.Children.Add(problem);
        Button export = new Button { Content = text("ExportVideo"), IsDefault = true, Padding = new Thickness(16, 2, 16, 2) };
        Button cancel = new Button { Content = MajdataText.Get("Cancel"), IsCancel = true, Padding = new Thickness(16, 2, 16, 2), Margin = new Thickness(8, 0, 0, 0) };
        StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(export);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Window window = new Window { Title = text("ExportVideo"), Content = panel, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = editor };
        window.Loaded += (sender, e) => start.Focus();
        export.Click += (sender, e) => {
            double from = Seconds(start.Text), to = Seconds(end.Text);
            problem.Text = Problem(from, to, end.Text.Trim() != "", length);
            problem.Visibility = problem.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            if (problem.Text != "") return;
            From = (float)from;
            // The end of the song means until the last note is over, as without an end time.
            To = to < length ? (float)to : 0;
            window.DialogResult = true;
        };
        return window.ShowDialog() == true;
    }
}
