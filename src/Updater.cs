// SPDX-License-Identifier: GPL-3.0-or-later
// Downloads a new maidit-k release from GitHub and installs it over this copy.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;

public static class MajdataUpdater
{
    private const string Latest = "https://api.github.com/repos/kioesac/maidit-k/releases/latest";
    private const string Files = "https://github.com/kioesac/maidit-k/releases/download/";

    // Called in place of opening the release page, after the user said yes to the new version.
    public static Process Start(ProcessStartInfo page, Window editor)
    {
        string app = AppContext.BaseDirectory, work = Path.Combine(app, "update");
        string source = Fetch(editor, page, work);
        if (source == null) return null;
        // The check can run while the editor is still opening, so let that finish first.
        editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
            bool closed = false;
            editor.Closed += (sender, e) => {
                if (closed) return;
                closed = true;
                try { Install(source, app, Path.Combine(app, "previous-version")); }
                catch (Exception error) { Failed(page, error); }
                Clear(work);
                Process.Start(new ProcessStartInfo(Path.Combine(app, "maidit-k.exe")) { WorkingDirectory = app });
            };
            CloseViewer(app);
            editor.Close();
            // The user can cancel at the question about unsaved changes. Then nothing is installed.
            if (!closed) { closed = true; Clear(work); }
        }));
        return null;
    }

    private static void Failed(ProcessStartInfo page, Exception error)
    {
        MessageBox.Show(string.Format(MajdataText.Get("UpdateFailed"), error.Message), "maidit-k");
        Process.Start(page);
    }

    private static void Clear(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (IOException) { } // The next update clears it.
        catch (UnauthorizedAccessException) { }
    }

    private static void CloseViewer(string app)
    {
        foreach (Process viewer in Process.GetProcessesByName("MajdataView"))
            if (Path.GetDirectoryName(viewer.MainModule.FileName) == app.TrimEnd('\\')) { viewer.Kill(); viewer.WaitForExit(5000); }
    }

    // Shows the progress. Returns the folder with the new version, or null if it was cancelled or failed.
    private static string Fetch(Window editor, ProcessStartInfo page, string work)
    {
        TextBlock text = new TextBlock { Text = string.Format(MajdataText.Get("Updating"), 0), Margin = new Thickness(0, 0, 0, 8) };
        ProgressBar bar = new ProgressBar { Height = 16, Width = 300 };
        Button cancel = new Button { Content = MajdataText.Get("Cancel"), IsCancel = true, Padding = new Thickness(16, 2, 16, 2), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        StackPanel panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(text);
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        Window window = new Window { Title = "maidit-k", Content = panel, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = editor };

        string source = null;
        Exception failure = null;
        bool finished = false;
        CancellationTokenSource stop = new CancellationTokenSource();
        IProgress<int> progress = new Progress<int>(percent => { bar.Value = percent; text.Text = string.Format(MajdataText.Get("Updating"), percent); });
        Task download = null;
        window.Loaded += async (sender, e) => {
            download = Task.Run(() => source = Download(Latest, Files, work, progress, stop.Token));
            try { await download; }
            catch (Exception error) { failure = error; }
            finished = true;
            window.Close();
        };
        window.Closed += (sender, e) => stop.Cancel();
        window.ShowDialog();
        bool cancelled = !finished;
        // After Cancel, wait until the download lets go of its files.
        try { download.Wait(); } catch (AggregateException) { }
        if (!cancelled && failure == null) return source;
        Clear(work);
        if (!cancelled) Failed(page, failure);
        return null;
    }

    // Downloads the newest release into the work folder, compares it with GitHub's checksum and unpacks it.
    public static string Download(string latest, string files, string work, IProgress<int> progress, CancellationToken stop)
    {
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        using (HttpClient client = new HttpClient())
        {
            client.DefaultRequestHeaders.Add("User-Agent", "maidit-k");
            JObject release = JObject.Parse(client.GetStringAsync(latest, stop).GetAwaiter().GetResult());
            JToken asset = release["assets"].FirstOrDefault(a => ((string)a["browser_download_url"]).StartsWith(files, StringComparison.Ordinal) && ((string)a["name"]).EndsWith(".zip", StringComparison.Ordinal));
            string digest = asset == null ? null : (string)asset["digest"];
            if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal)) throw new InvalidDataException("The release has no ZIP with a checksum.");

            string zip = Path.Combine(work, "update.zip");
            using (HttpResponseMessage response = client.GetAsync((string)asset["browser_download_url"], HttpCompletionOption.ResponseHeadersRead, stop).GetAwaiter().GetResult())
            using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                response.EnsureSuccessStatusCode();
                long size = (long)asset["size"], done = 0;
                using (Stream input = response.Content.ReadAsStreamAsync(stop).GetAwaiter().GetResult())
                using (FileStream output = File.Create(zip))
                {
                    byte[] buffer = new byte[81920];
                    int read, shown = 0;
                    while ((read = input.ReadAsync(buffer, 0, buffer.Length, stop).GetAwaiter().GetResult()) > 0)
                    {
                        output.Write(buffer, 0, read);
                        hash.AppendData(buffer, 0, read);
                        done += read;
                        int percent = (int)Math.Min(99, done * 100 / size);
                        if (percent != shown) progress.Report(shown = percent);
                    }
                }
                if (!string.Equals("sha256:" + Convert.ToHexString(hash.GetHashAndReset()), digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download is damaged.");
            }

            ZipFile.ExtractToDirectory(zip, Path.Combine(work, "files"));
            string source = Path.Combine(work, "files", "maidit-k");
            if (!File.Exists(Path.Combine(source, "maidit-k.exe"))) throw new InvalidDataException("The ZIP does not contain maidit-k.");
            return source;
        }
    }

    // Moves the new files in and the replaced ones to the previous folder. Windows allows that for files in use.
    // shortcut: files that a new version no longer has stay behind, list them here once a leftover does harm.
    public static void Install(string source, string app, string previous)
    {
        if (Directory.Exists(previous)) Directory.Delete(previous, true);
        List<Action> undo = new List<Action>();
        try
        {
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(source, file), target = Path.Combine(app, name), old = Path.Combine(previous, name);
                if (File.Exists(target))
                {
                    if (name == "EditorSetting.json" || File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(target))) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(old));
                    File.Move(target, old);
                    undo.Add(() => File.Move(old, target));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(file, target);
                undo.Add(() => File.Delete(target));
            }
        }
        catch
        {
            undo.Reverse();
            foreach (Action step in undo) try { step(); } catch (IOException) { }
            throw;
        }
    }
}
