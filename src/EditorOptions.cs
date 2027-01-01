// SPDX-License-Identifier: GPL-3.0-or-later
// Extra rows in the editor settings window. Labels follow the panel's language list: zh-CN, en-US, ja.
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

public static class MajdataEditorOptions
{
    private static readonly string[] InsideText = { "背景暗度（内侧）", "Background Dim (inside)", "背景の暗さ（内側）" };
    private static readonly string[] OutsideText = { "背景暗度（外侧）", "Background Dim (outside)", "背景の暗さ（外側）" };
    private static readonly string[] FillsText = { "视频填满整个窗口", "Video fills whole window", "動画をウィンドウ全体に表示" };
    private static readonly string[] OnlyText = { "仅在录制时显示视频", "Show video only when recording", "録画時のみ動画を表示" };
    private static readonly string[] SensorsText = { "显示触摸感应区", "Show sensors", "センサーを表示" };
    private static readonly string[] MinesText = { "自动演奏避开地雷", "Autoplay avoids mines", "オートプレイでマインを避ける" };

    private static float Parse(string text, float fallback)
    {
        float value;
        // Current culture like the existing box, but no thousands separators: "0,6" must not become 6.
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) || !float.IsFinite(value)) return fallback;
        return Math.Clamp(value, 0f, 1f);
    }

    private static void Place(Grid grid, UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static Label AddCheck(Window panel, Grid grid, string name, bool value, int row)
    {
        CheckBox check = new CheckBox { IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        Label label = new Label();
        StackPanel line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(check);
        line.Children.Add(label);
        Grid.SetColumnSpan(line, 2);
        Place(grid, line, row, 0);
        panel.RegisterName(name, check);
        return label;
    }

    public static void Load(Window panel, bool fills, float outside, bool only, bool sensors, bool mines)
    {
        // WPF can raise Loaded again on the same window, for example after a theme change.
        if (panel.FindName("VideoFillsWindow") != null) return;
        Grid grid = (Grid)panel.Content;
        int row = Grid.GetRow((TextBox)panel.FindName("ViewerCover"));
        // Replace the old label: its localization binding would overwrite a changed text.
        grid.Children.Remove(grid.Children.OfType<Label>().Single(label => Grid.GetRow(label) == row));
        foreach (UIElement child in grid.Children)
            if (Grid.GetRow(child) > row) Grid.SetRow(child, Grid.GetRow(child) + 5);
        for (int i = 0; i < 5; i++) grid.RowDefinitions.Insert(row + 1, new RowDefinition { Height = GridLength.Auto });

        Label insideLabel = new Label(), outsideLabel = new Label();
        TextBox box = new TextBox { Text = outside.ToString() };
        Place(grid, insideLabel, row, 0);
        Place(grid, outsideLabel, row + 1, 0);
        Place(grid, box, row + 1, 1);
        panel.RegisterName("ViewerCoverOutside", box);
        Label fillsLabel = AddCheck(panel, grid, "VideoFillsWindow", fills, row + 2);
        Label onlyLabel = AddCheck(panel, grid, "VideoOnlyWhenRecording", only, row + 3);
        Label sensorsLabel = AddCheck(panel, grid, "ShowSensors", sensors, row + 4);
        Label minesLabel = AddCheck(panel, grid, "AvoidMines", mines, row + 5);

        box.SetBinding(UIElement.IsEnabledProperty, new Binding("IsChecked") { Source = panel.FindName("VideoFillsWindow") });
        box.MouseWheel += (sender, e) => {
            float value = Parse(box.Text, float.NaN);
            // Rounding hides float noise such as 0.70000005.
            if (!float.IsNaN(value)) box.Text = Math.Clamp(MathF.Round(value + (e.Delta > 0 ? 0.1f : -0.1f), 3), 0f, 1f).ToString();
        };

        ComboBox language = (ComboBox)panel.FindName("LanguageComboBox");
        Action translate = () => {
            insideLabel.Content = InsideText[language.SelectedIndex];
            outsideLabel.Content = OutsideText[language.SelectedIndex];
            fillsLabel.Content = FillsText[language.SelectedIndex];
            onlyLabel.Content = OnlyText[language.SelectedIndex];
            sensorsLabel.Content = SensorsText[language.SelectedIndex];
            minesLabel.Content = MinesText[language.SelectedIndex];
        };
        language.SelectionChanged += (sender, e) => translate();
        translate();
    }

    private static bool IsChecked(Window panel, string name) { return ((CheckBox)panel.FindName(name)).IsChecked == true; }

    public static bool VideoFillsWindow(Window panel) { return IsChecked(panel, "VideoFillsWindow"); }

    public static bool VideoOnlyWhenRecording(Window panel) { return IsChecked(panel, "VideoOnlyWhenRecording"); }

    public static bool ShowSensors(Window panel) { return IsChecked(panel, "ShowSensors"); }

    public static bool AvoidMines(Window panel) { return IsChecked(panel, "AvoidMines"); }

    public static float BackgroundCoverOutside(Window panel, float previous)
    {
        return Parse(((TextBox)panel.FindName("ViewerCoverOutside")).Text, previous);
    }
}
