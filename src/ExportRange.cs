// SPDX-License-Identifier: GPL-3.0-or-later
// The window before a video export: which part of the song, and the size and frame rate of the video.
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

    // The same time as a text that Seconds reads.
    public static string Text(double seconds)
    {
        long thousandths = (long)Math.Round(seconds * 1000);
        return thousandths / 60000 + ":" + (thousandths % 60000 / 1000m).ToString("00.000", CultureInfo.InvariantCulture);
    }

    // Returns what is wrong with a part, or null.
    public static string Problem(double from, double to, bool hasEnd, double length)
    {
        if (!(from < length)) return string.Format(MajdataText.Get("ExportStartWrong"), (int)length / 60 + ":" + ((int)length % 60).ToString("00"));
        return hasEnd && !(to > from) ? MajdataText.Get("ExportEndWrong") : null;
    }

    private static T AddRow<T>(Panel panel, string label, T box) where T : Control
    {
        box.VerticalContentAlignment = VerticalAlignment.Center;
        StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(new Label { Content = MajdataText.Get(label), Width = 100, Padding = new Thickness(0, 3, 0, 3), Target = box });
        row.Children.Add(box);
        panel.Children.Add(row);
        return box;
    }

    // A list of numbers and their names, which starts with the number of the last export.
    private static ComboBox AddChoice(Panel panel, string label, object setting, string field, int[] numbers, params string[] names)
    {
        ComboBox box = AddRow(panel, label, new ComboBox { Width = 150, ItemsSource = names, Tag = numbers });
        box.SelectedIndex = Math.Max(0, Array.IndexOf(numbers, (int)setting.GetType().GetField(field).GetValue(setting)));
        return box;
    }

    private static void Keep(ComboBox box, object setting, string field) { setting.GetType().GetField(field).SetValue(setting, ((int[])box.Tag)[box.SelectedIndex]); }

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
        panel.Children.Add(new TextBlock { Text = MajdataText.Get("ExportNote"), TextWrapping = TextWrapping.Wrap });
        TextBox start = AddRow(panel, "ExportStart", new TextBox { Width = 90 }), end = AddRow(panel, "ExportEnd", new TextBox { Width = 90 });
        foreach (TextBox box in new[] { start, end })
        {
            Button now = new Button { Content = MajdataText.Get("ExportNow"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0) };
            now.Click += (sender, e) => box.Text = Text(Bass.BASS_ChannelBytes2Seconds(music, Bass.BASS_ChannelGetPosition(music)));
            ((Panel)box.Parent).Children.Add(now);
        }
        panel.Children.Add(new TextBlock { Text = MajdataText.Get("ExportHint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.7 });
        object setting = type.GetField("editorSetting", Any).GetValue(editor);
        ComboBox size = AddChoice(panel, "ExportSize", setting, "exportHeight", new[] { 0, 720, 1080 }, MajdataText.Get("ExportSameSize"), "720p (1280x720)", "1080p (1920x1080)");
        ComboBox rate = AddChoice(panel, "ExportRate", setting, "exportRate", new[] { 60, 30 }, "60 fps", "30 fps");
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
            Keep(size, setting, "exportHeight");
            Keep(rate, setting, "exportRate");
            type.GetMethod("SaveEditorSetting").Invoke(editor, null);
            window.DialogResult = true;
        };
        return window.ShowDialog() == true;
    }
}
