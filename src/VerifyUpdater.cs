// SPDX-License-Identifier: GPL-3.0-or-later
// Checks downloading and installing an update against a small local server, without touching the app folder.
// Usage: dotnet VerifyUpdater.dll app-folder
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal static class VerifyUpdater
{
    private const string Site = "http://localhost:8016/";
    private static MethodInfo DownloadMethod, InstallMethod;
    private static int Checks;
    private static byte[] Zip;
    private static string Release;
    private static bool Slow;

    private static void Check(bool condition,string description)
    {
        Checks++;
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static Exception Try(Action action)
    {
        try { action(); return null; }
        catch (TargetInvocationException e) { return e.InnerException; }
    }

    private static byte[] Pack(params string[] names)
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream,ZipArchiveMode.Create))
            foreach (string name in names)
                using (Stream entry = zip.CreateEntry(name).Open()) entry.Write(Encoding.UTF8.GetBytes("new " + name));
        return stream.ToArray();
    }

    private static string Asset(string url,string digest)
    {
        return "{\"assets\":[{\"name\":\"notes.txt\",\"size\":1,\"browser_download_url\":\"" + Site + "files/notes.txt\"},{\"name\":\"maidit-k-v9.zip\",\"size\":" + Zip.Length +
            ",\"digest\":" + (digest == null ? "null" : "\"" + digest + "\"") + ",\"browser_download_url\":\"" + url + "\"}]}";
    }

    private static string Digest() { return "sha256:" + Convert.ToHexString(SHA256.HashData(Zip)).ToLowerInvariant(); }

    private static void Listen()
    {
        HttpListener server = new HttpListener();
        server.Prefixes.Add(Site);
        server.Start();
        new Thread(() => {
            while (true)
            {
                HttpListenerContext context = server.GetContext();
                byte[] body = context.Request.Url.AbsolutePath == "/latest" ? Encoding.UTF8.GetBytes(Release) : Zip;
                try
                {
                    context.Response.ContentLength64 = body.Length;
                    if (Slow && body == Zip) { context.Response.OutputStream.Write(body,0,1); context.Response.OutputStream.Flush(); Thread.Sleep(1500); context.Response.Abort(); continue; }
                    context.Response.OutputStream.Write(body,0,body.Length);
                    context.Response.Close();
                }
                catch (Exception) { } // The other side hung up.
            }
        }) { IsBackground = true }.Start();
    }

    private static string Download(string work,CancellationToken stop)
    {
        return (string)DownloadMethod.Invoke(null,new object[] {Site + "latest",Site + "files/",work,new Progress<int>(),stop});
    }

    private static void CheckDownload(string root)
    {
        string work = Path.Combine(root,"update"), result = null;
        Zip = Pack("maidit-k/maidit-k.exe","maidit-k/Skin/tap.png");
        Release = Asset(Site + "files/maidit-k-v9.zip",Digest());
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work,"leftover.txt"),"from an interrupted update");
        Check(Try(() => result = Download(work,CancellationToken.None)) == null && File.ReadAllText(Path.Combine(result,"Skin","tap.png")) == "new maidit-k/Skin/tap.png","a good release is downloaded and unpacked");
        Check(!File.Exists(Path.Combine(work,"leftover.txt")),"leftovers of an interrupted update are cleared");

        string good = Digest();
        Zip[Zip.Length / 2] ^= 1;
        Check(Try(() => Download(work,CancellationToken.None)) is InvalidDataException && !Directory.Exists(Path.Combine(work,"files")),"a damaged download is refused before it is unpacked");
        Zip[Zip.Length / 2] ^= 1;
        Release = Asset(Site + "files/maidit-k-v9.zip",null);
        Check(Try(() => Download(work,CancellationToken.None)) is InvalidDataException,"a ZIP without a checksum is refused");
        Release = Asset("http://localhost:8016.example.com/files/maidit-k-v9.zip",good);
        Check(Try(() => Download(work,CancellationToken.None)) is InvalidDataException,"a ZIP from another site is refused");
        Release = "{\"assets\":[]}";
        Check(Try(() => Download(work,CancellationToken.None)) is InvalidDataException,"a release without a ZIP is refused");
        Zip = Pack("something/else.exe");
        Release = Asset(Site + "files/maidit-k-v9.zip",Digest());
        Check(Try(() => Download(work,CancellationToken.None)) is InvalidDataException,"a ZIP of something else is refused");
        Zip = Pack("maidit-k/maidit-k.exe","../../../outside.txt");
        Release = Asset(Site + "files/maidit-k-v9.zip",Digest());
        Check(Try(() => Download(work,CancellationToken.None)) is IOException && !File.Exists(Path.Combine(root,"..","outside.txt")) && !File.Exists(Path.Combine(root,"outside.txt")),"a ZIP cannot write outside the update folder");

        Slow = true;
        CancellationTokenSource stop = new CancellationTokenSource(300);
        DateTime start = DateTime.Now;
        Check(Try(() => Download(work,stop.Token)) is OperationCanceledException && (DateTime.Now - start).TotalSeconds < 1.2,"Cancel stops a stuck download");
        Check(Try(() => Download(work,CancellationToken.None)) != null,"a broken connection is an error");
        Slow = false;
    }

    private static void Write(string folder,string name,string text)
    {
        string file = Path.Combine(folder,name);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,text);
    }

    private static string Contents(string folder)
    {
        return string.Join("|",Directory.GetFiles(folder,"*",SearchOption.AllDirectories).OrderBy(f => f,StringComparer.Ordinal).Select(f => Path.GetRelativePath(folder,f) + "=" + File.ReadAllText(f)));
    }

    private static void CheckInstall(string root)
    {
        string source = Path.Combine(root,"new"), app = Path.Combine(root,"app"), previous = Path.Combine(root,"previous");
        Action fill = () => {
            foreach (string folder in new[] {source,app,previous}) if (Directory.Exists(folder)) Directory.Delete(folder,true);
            Write(source,"a.dll","2"); Write(source,"EditorSetting.json","default"); Write(source,"same.dll","s"); Write(source,"Skin\\tap.png","2"); Write(source,"z\\added.dll","2");
            Write(app,"a.dll","1"); Write(app,"EditorSetting.json","mine"); Write(app,"same.dll","s"); Write(app,"Skin\\tap.png","1"); Write(app,"chart\\maidata.txt","chart");
            Write(previous,"older.dll","0");
        };
        Action install = () => InstallMethod.Invoke(null,new object[] {source,app,previous});
        fill();
        Check(Try(install) == null && Contents(app) == "EditorSetting.json=mine|Skin\\tap.png=2|a.dll=2|chart\\maidata.txt=chart|same.dll=s|z\\added.dll=2","new files replace old ones, settings and charts stay: " + Contents(app));
        Check(Contents(previous) == "Skin\\tap.png=1|a.dll=1","only the replaced files are kept: " + Contents(previous));
        fill();
        File.Delete(Path.Combine(app,"EditorSetting.json"));
        Check(Try(install) == null && File.ReadAllText(Path.Combine(app,"EditorSetting.json")) == "default","missing settings are added");

        // A file that another program holds stops the update halfway.
        foreach (string held in new[] {"a.dll","Skin\\tap.png"})
        {
            fill();
            string before = Contents(app);
            Exception error;
            using (new FileStream(Path.Combine(app,held),FileMode.Open,FileAccess.Read,FileShare.Read)) error = Try(install);
            Check(error is IOException && Contents(app) == before,"a failed update puts everything back, with " + held + " held: " + Contents(app));
        }
        fill();
        using (new FileStream(Path.Combine(app,"a.dll"),FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete))
            Check(Try(install) == null && File.ReadAllText(Path.Combine(app,"a.dll")) == "2","files that a program is running from can be replaced");
    }

    private static int Main(string[] args)
    {
        string app = Path.GetFullPath(args[0]), root = Path.Combine(Path.GetTempPath(),"maidit-k-updater-" + Guid.NewGuid().ToString("N"),"test");
        AssemblyLoadContext.Default.Resolving += (context,name) => {
            string file = Path.Combine(app,name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        Type updater = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(app,"MajdataPreview.dll")).GetType("MajdataUpdater",true);
        DownloadMethod = updater.GetMethod("Download");
        InstallMethod = updater.GetMethod("Install");
        try
        {
            Directory.CreateDirectory(root);
            Listen();
            CheckDownload(root);
            CheckInstall(root);
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message + "\n" + e.StackTrace);
            return 1;
        }
        finally { Directory.Delete(Path.GetDirectoryName(root),true); }
        Console.WriteLine("PASS: " + Checks + " update checks.");
        return 0;
    }
}
