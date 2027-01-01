// SPDX-License-Identifier: GPL-3.0-or-later
// Texts in the editor's languages, zh-CN, en-US, ja: messages Majdata always shows in Chinese, update checks, and the added menus.
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public static class MajdataText
{
    public static string Language = "en-US";

    private static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
    {
        { "UnhandledErrorTitle", new[] { "发生错误", "An error occurred", "エラーが発生しました" } },
        { "SoftwareRendering", new[] { "正在以软件渲染模式运行", "Running in software rendering mode.", "ソフトウェア・レンダリング・モードで動作" } },
        { "DecodeFailed", new[] { "mp3/ogg解码失败。\n", "Cannot decode the mp3/ogg file.\n", "mp3/oggをデコードできません。\n" } },
        { "ReadErrorTitle", new[] { "读取谱面时出现错误", "Cannot read this chart", "譜面を読み込めません" } },
        { "ReadErrorBeforeLine", new[] { "在maidata.txt第", "Line ", "maidata.txtの" } },
        { "ReadErrorAfterLine", new[] { "行:\n", " of maidata.txt:\n", "行目:\n" } },
        { "ImageFilter", new[] { "图片|*.png;*.jpg", "Images|*.png;*.jpg", "画像|*.png;*.jpg" } },
        { "DxNotSupported", new[] { "无理检测暂时不支持dx谱面！", "The impossible note check does not support DX charts yet.", "無理押しチェッカーはまだでらっくす譜面に対応していません。" } },
        { "Warning", new[] { "警告", "Warning", "警告" } },
        { "CursorLine", new[] { "{0} 行", "Line {0}", "{0} 行目" } },
        { "CursorLineEmpty", new[] { "行", "Line", "行" } },
        { "NewVersionDetected", new[] { "检查到新版本 {0}\n(当前版本为 {1})\n\n是否下载并安装？", "New version: {0}\n(You have {1})\n\nDo you want to download and install it?", "新しいバージョンがあります: {0}\n(現在のバージョン: {1})\n\nダウンロードしてインストールしますか？" } },
        { "NoNewVersion", new[] { "您已经是最新版本了，无需更新", "You are already at the latest version", "最新バージョンを使用しています。" } },
        { "AutoUpdateCheckTip", new[] { "(你可以在编辑器设置中禁用自动检查更新功能)", "You can turn this check off in Setting > Editor Setting.", "（エディタの設定で自動更新チェックをオフにできます）" } },
        { "RequestFail", new[] { "网络请求失败，请检查网络后重试", "Failed to fetch data, please check your internet connection.", "通信に失敗しました。インターネット接続を確認してください。" } },
        { "Updating", new[] { "正在下载新版本… {0}%", "Downloading the new version... {0}%", "新しいバージョンをダウンロード中… {0}%" } },
        { "Cancel", new[] { "取消", "Cancel", "キャンセル" } },
        { "UpdateFailed", new[] { "更新失败，当前版本保持不变。将打开下载页面。\n\n{0}", "The update failed, so you still have the old version. The download page opens next.\n\n{0}", "更新に失敗しました。現在のバージョンはそのままです。ダウンロードページを開きます。\n\n{0}" } },
        { "ExportNote", new[] { "视频会导出到谱面文件夹。", "The video will be saved in the chart folder.", "動画は譜面フォルダーに保存されます。" } },
        { "ExportStart", new[] { "开始时间", "Start time", "開始時間" } },
        { "ExportEnd", new[] { "结束时间", "End time", "終了時間" } },
        { "ExportNow", new[] { "当前位置", "Current position", "現在の位置" } },
        { "ExportHint", new[] { "例如 1:05.5。留空则导出整首歌。", "For example 1:05.5. Leave both empty to export the whole song.", "例: 1:05.5。空欄のままなら曲全体を書き出します。" } },
        { "ExportSize", new[] { "尺寸", "Size", "サイズ" } },
        { "ExportSameSize", new[] { "与播放器窗口相同", "Same as viewer", "ビューアーと同じ" } },
        { "ExportRate", new[] { "帧率", "Frame rate", "フレームレート" } },
        { "ExportPreparing", new[] { "正在准备…", "Preparing...", "準備中…" } },
        { "ExportLeft", new[] { "{0}%，剩余 {1}", "{0}%, {1} left", "{0}%、残り {1}" } },
        { "ExportStartWrong", new[] { "开始时间应在 0:00 到 {0} 之间。", "The start time must be between 0:00 and {0}.", "開始時間は 0:00 から {0} の間にしてください。" } },
        { "ExportEndWrong", new[] { "结束时间必须晚于开始时间。", "The end time must be later than the start time.", "終了時間は開始時間より後にしてください。" } },
        { "ToggleMine", new[] { "设为地雷 / 取消地雷", "Make Mine / Undo Mine", "マインにする / 元に戻す" } },
        { "SyntaxCheck", new[] { "语法检查", "Syntax Check", "構文チェック" } },
        { "MineCheck", new[] { "地雷检查", "Mine Check", "マインチェック" } },
        { "MineNone", new[] { "玩家不会碰到任何地雷", "The player touches no mines", "プレイヤーが触れるマインはありません" } },
        { "MineFound", new[] { "玩家会碰到 {0} 个地雷。双击或按 Enter 选中该处文本。", "Mines the player touches: {0}. Double-click or press Enter to select the text.", "プレイヤーが触れるマイン: {0}件。ダブルクリックかEnterでその部分を選択します。" } },
        { "MineTouched", new[] { "第 {0} 行，{1}：{3} 会碰到地雷 {2}", "Line {0}, {1}: {3} touches the mine {2}", "{0} 行目、{1}: {3} がマイン {2} に触れます" } },
        { "ErrorCount", new[] { "错误: {0}", "Errors: {0}", "エラー: {0}" } },
        { "BgmTip", new[] { "此选项会影响BGM、录制模式启动音效、节拍提示音和AP音效", "Volume of the music, the record mode start sound, the clock count and the AP sound", "BGM、録画モードの開始音、クロック音、AP音の音量" } },
        { "AnswerTip", new[] { "此选项会影响正解音", "Volume of the answer sound", "アンサー音の音量" } },
        { "JudgeTip", new[] { "此选项会影响Tap与Hold的判定音效", "Volume of the Tap and Hold hit sounds", "TapとHoldの判定音の音量" } },
        { "SlideTip", new[] { "此选项会影响Slide与Break-Slide的启动音效", "Volume of the Slide and Break Slide start sounds", "SlideとBreak Slideの開始音の音量" } },
        { "BreakTip", new[] { "此选项会影响Break的判定音效与CP时的音效（欢呼声）", "Volume of the Break hit sound and its Critical Perfect cheer", "Breakの判定音とCP時の音（歓声）の音量" } },
        { "BreakSlideTip", new[] { "此选项会影响Break-Slide完成时的判定音效与CP时的音效（欢呼声）", "Volume of the Break Slide finish sound and its Critical Perfect cheer", "Break Slide完了時の判定音とCP時の音（歓声）の音量" } },
        { "ExTip", new[] { "此选项会影响Ex-note的判定音效", "Volume of the EX note hit sound", "EXノートの判定音の音量" } },
        { "TouchTip", new[] { "此选项会影响Touch的判定音效", "Volume of the Touch hit sound", "Touchの判定音の音量" } },
        { "HanabiTip", new[] { "此选项会影响烟花的音效与Touch-Hold按住音效", "Volume of the fireworks sound and the Touch Hold sound", "花火の音とTouch Holdを押している間の音の音量" } }
    };

    private static string Pick(string[] texts) { return texts[Language == "zh-CN" ? 0 : Language == "ja" ? 2 : 1]; }

    public static string[] All(string key) { return Texts[key]; }

    public static string Get(string key) { return Pick(Texts[key]); }

    // English puts the word before the number, so this replaces the whole number + " 行".
    public static string CursorLine(string number) { return string.Format(Get("CursorLine"), number); }

    private static void Translate(DependencyObject element, DependencyProperty property)
    {
        string text = element.GetValue(property) as string;
        string[] texts = Texts.Values.FirstOrDefault(t => t[0] == text);
        // Leave equal texts alone: setting a value cuts the binding of a text that is already localized.
        if (texts != null && Pick(texts) != text) element.SetValue(property, Pick(texts));
    }

    // For texts written in the window files. Call it when the window has loaded.
    public static void Translate(DependencyObject root)
    {
        if (root is FrameworkElement) Translate(root, FrameworkElement.ToolTipProperty);
        if (root is ContentControl) Translate(root, ContentControl.ContentProperty);
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) Translate(child);
    }
}
