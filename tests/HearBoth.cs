// HearBoth.exe - Phase 1 test, not part of the app: can this PC play the iPhone's sound and its own through the AirPods?
//   HearBoth.exe              connect the phone; S = one AirPod each, B = both in both ears, L = list sounds, Q = quit
//   HearBoth.exe --auto 40    connect, measure for 40 s and stop: no keys, no questions
//   HearBoth.exe --list       list phones that can play through this PC, connect nothing
//   HearBoth.exe --selftest   check the "one AirPod each" part with a quiet tone, no phone needed
//   HearBoth.exe --tap        which apps are listening to this PC's output? (their level follows a quiet pattern we play)
//   HearBoth.exe --reset      put every app back to both ears (only needed if this was killed while split)
// Everything shown is also written to hearboth.log next to the exe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using WA = global::Windows.Media.Audio;
using WE = global::Windows.Devices.Enumeration;
using WF = global::Windows.Foundation;

static class HearBoth
{
    // ---- Core Audio: the sounds playing on the default output, and their left/right volume
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr prm, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void OpenPropertyStore(int access, out IPropertyStore ps);
    }
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { void GetCount(out int c); void GetAt(int i, out PROPERTYKEY k); void GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { void GetAudioSessionControl(); void GetSimpleAudioVolume(); void GetSessionEnumerator(out IAudioSessionEnumerator e); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int s); void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string n); void SetDisplayName(); void GetIconPath(); void SetIconPath();
        void GetGroupingParam(); void SetGroupingParam(); void Register(); void Unregister();
        void GetSessionIdentifier(); void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out int pid);
    }
    [ComImport, Guid("1C158861-B533-4B30-B1CF-E853E51C59B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChannelAudioVolume { void GetChannelCount(out int n); void SetChannelVolume(int ch, float v, IntPtr ctx); void GetChannelVolume(int ch, out float v); }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter { void GetPeakValue(out float p); void GetMeteringChannelCount(out int n); void GetChannelsPeakValues(int n, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] v); }

    sealed class Sound
    {
        public string Id, Name; public int Pid; public IChannelAudioVolume Vol; public IMeter Meter; public float Peak;
        public float[] Get() { int n; Vol.GetChannelCount(out n); var v = new float[n]; for (int i = 0; i < n; i++) Vol.GetChannelVolume(i, out v[i]); return v; }
        public void Set(float[] v) { for (int i = 0; i < v.Length; i++) Vol.SetChannelVolume(i, v[i], IntPtr.Zero); }
    }

    static IMMDevice Output()
    {
        var en = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IMMDevice d; en.GetDefaultAudioEndpoint(0, 1, out d); return d;
    }
    static object Open(IMMDevice d, Type t) { var iid = t.GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); return o; }
    static string OutputName()
    {
        IPropertyStore ps; Output().OpenPropertyStore(0, out ps);
        var k = new PROPERTYKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 }; PROPVARIANT v; ps.GetValue(ref k, out v);
        return v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "?";
    }
    static float[] OutputPeaks()
    {
        var m = (IMeter)Open(Output(), typeof(IMeter)); int n; m.GetMeteringChannelCount(out n); var v = new float[n]; m.GetChannelsPeakValues(n, v); return v;
    }
    // An app using the AirPods' microphone puts them in phone-call mode: one channel, so both ears get the same.
    static bool CallMode() { return OutputPeaks().Length < 2; }
    const string CallAdvice = "The AirPods are in phone-call mode (mono): an app is using their microphone. Close Discord and other call apps, or pick another mic in Settings > System > Sound > Input.";
    static List<Sound> Sounds()
    {
        var list = new List<Sound>();
        IAudioSessionEnumerator e; ((IAudioSessionManager2)Open(Output(), typeof(IAudioSessionManager2))).GetSessionEnumerator(out e);
        int n; e.GetCount(out n);
        for (int i = 0; i < n; i++) try
        {
            object o; e.GetSession(i, out o); var c = (IAudioSessionControl2)o;
            var s = new Sound { Vol = (IChannelAudioVolume)o, Meter = (IMeter)o }; string shown;
            c.GetSessionInstanceIdentifier(out s.Id); c.GetProcessId(out s.Pid); c.GetDisplayName(out shown); ((IMeter)o).GetPeakValue(out s.Peak);
            try { s.Name = Process.GetProcessById(s.Pid).ProcessName; } catch { s.Name = "pid " + s.Pid; }
            if (!string.IsNullOrEmpty(shown)) s.Name += " \"" + shown + "\"";
            list.Add(s);
        }
        catch (Exception ex) { Say("  (one sound couldn't be read: " + ex.Message + ")"); }
        return list;
    }

    // ---- one AirPod each: the phone keeps channel 0 (left), everything else keeps channel 1 (right)
    static readonly Dictionary<string, float[]> before = new Dictionary<string, float[]>();
    static readonly HashSet<string> pcSounds = new HashSet<string>();
    static readonly int me = Process.GetCurrentProcess().Id;
    static readonly object gate = new object();

    // Windows plays the phone from a svchost whose sound is named "... A2DP SNK"; failing that, whatever appeared after it connected.
    static List<Sound> PhoneSounds(List<Sound> all)
    {
        var named = all.Where(s => s.Name.Contains("A2DP SNK")).ToList();
        return named.Count > 0 ? named : all.Where(s => !pcSounds.Contains(s.Id)).ToList();
    }
    static void Keep(Sound s, int channel)
    {
        var v = s.Get(); if (v.Length < 2) { Say("  " + s.Name + " is mono: can't be moved to one ear"); return; }
        if (!before.ContainsKey(s.Id)) before[s.Id] = (float[])v.Clone();
        for (int i = 0; i < v.Length; i++) v[i] = i == channel ? before[s.Id][i] : 0;
        s.Set(v);
    }
    static void Split()
    {
        lock (gate)
        {
            if (CallMode()) { Say("Can't give each its own ear. " + CallAdvice); return; }
            var all = Sounds(); var phone = PhoneSounds(all);
            if (phone.Count == 0) { Say("Can't find the phone's sound. Play something on the iPhone, then press S again."); return; }
            foreach (var s in all) Keep(s, phone.Contains(s) ? 0 : 1);
            Say("ONE EACH: left = phone (" + string.Join(", ", phone.Select(s => s.Name)) + "), right = PC (" + string.Join(", ", all.Except(phone).Select(s => s.Name)) + ")");
        }
    }
    static void Both()
    {
        lock (gate)
        {
            if (before.Count > 0) foreach (var s in Sounds()) { float[] v; if (before.TryGetValue(s.Id, out v)) s.Set(v); }
            before.Clear();
        }
    }
    static void List()
    {
        var all = Sounds(); var phone = PhoneSounds(all);
        foreach (var s in all) Say("  " + (phone.Contains(s) ? "phone? " : "pc     ") + s.Name + "  level " + s.Peak.ToString("0.000") + "  ears " + string.Join("/", s.Get().Select(x => x.ToString("0.##"))));
    }

    // ---- where does it stutter? Dropouts in the phone's sound as it reaches this PC, and whether a PC app plays the same sound.
    // Real sound is hardly ever exactly 0, so a short run of zeros between sound is a hole in what the phone delivered.
    internal sealed class Holes
    {
        public int Count; public double LostMs, HeardMs; double zeroFrom = -1, last = -1; bool heard;
        public void Add(double ms, float peak)
        {
            if (peak > 0)
            {
                if (heard && zeroFrom >= 0) { double gap = ms - zeroFrom; if (gap >= 20 && gap <= 1500) { Count++; LostMs += gap; } }
                if (last >= 0 && zeroFrom < 0) HeardMs += ms - last;
                heard = true; zeroFrom = -1;
            }
            else if (zeroFrom < 0) zeroFrom = ms;
            last = ms;
        }
    }
    internal static double Alike(List<float> a, List<float> b)      // 1 = the two go up and down together, 0 = unrelated
    {
        if (a.Count < 50) return 0;
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Count; i++) { double x = a[i] - ma, y = b[i] - mb; ab += x * y; aa += x * x; bb += y * y; }
        return aa < 1e-9 || bb < 1e-9 ? 0 : ab / Math.Sqrt(aa * bb);
    }
    // The same, trying up to 600 ms either way. lag > 0: b comes after a.
    internal static double AlikeShifted(List<float> a, List<float> b, double msPerSample, out int lagMs)
    {
        int max = (int)(600 / msPerSample), at = 0; double best = 0;
        for (int d = -max; d <= max; d++)
        {
            int n = a.Count - Math.Abs(d); if (n < 200) continue;
            double x = Alike(a.GetRange(d < 0 ? -d : 0, n), b.GetRange(d > 0 ? d : 0, n)); if (x > best) { best = x; at = d; }
        }
        lagMs = (int)Math.Round(at * msPerSample); return best;
    }
    static volatile bool measuring;
    static void Measure()
    {
        timeBeginPeriod(1);
        try
        {
            var t = Stopwatch.StartNew(); int round = 0;
            while (measuring)
            {
                var all = Sounds(); var phone = PhoneSounds(all).FirstOrDefault(); var pc = all.Where(s => !PhoneSounds(all).Contains(s)).ToList();
                if (phone == null) { Thread.Sleep(1000); continue; }
                var h = new Holes(); var a = new List<float>(); var b = pc.Select(x => new List<float>()).ToList(); double end = t.Elapsed.TotalMilliseconds + 10000, slowest = 0, was = -1, began = t.Elapsed.TotalMilliseconds;
                while (measuring && t.Elapsed.TotalMilliseconds < end)
                {
                    float v; phone.Meter.GetPeakValue(out v); double ms = t.Elapsed.TotalMilliseconds; h.Add(ms, v); a.Add(v);
                    for (int i = 0; i < pc.Count; i++) { pc[i].Meter.GetPeakValue(out v); b[i].Add(v); }
                    if (was >= 0) slowest = Math.Max(slowest, ms - was); was = ms; Thread.Sleep(5);
                }
                double per = (was - began) / Math.Max(1, a.Count - 1);
                string same = string.Join(", ", pc.Select((x, i) => { int lag; double q = AlikeShifted(a, b[i], per, out lag); return new { x.Name, R = q, Lag = lag }; }).Where(x => x.R > 0.4).Select(x => x.Name + " " + x.R.ToString("0.00") + " (" + (x.Lag >= 0 ? "+" : "") + x.Lag + " ms)"));
                Say("  [measure " + ++round + "] phone sound arriving: " + h.Count + " dropouts, " + (int)h.LostMs + " ms lost, " + (h.HeardMs / 1000).ToString("0.0") + " s of sound; PC apps playing the same sound: " + (same == "" ? "none" : same) + "; slowest sample " + (int)slowest + " ms");
            }
        }
        catch (Exception ex) { Say("  measuring stopped: " + ex.Message); }
        finally { timeEndPeriod(1); }
    }
    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
    [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

    // ---- the phone
    static T Wait<T>(WF.IAsyncOperation<T> op, int seconds)
    {
        for (int i = 0; i < seconds * 20 && op.Status == WF.AsyncStatus.Started; i++) Thread.Sleep(50);
        if (op.Status == WF.AsyncStatus.Completed) return op.GetResults();
        if (op.Status == WF.AsyncStatus.Started) { op.Cancel(); throw new TimeoutException("Windows didn't answer within " + seconds + " s"); }
        throw op.ErrorCode ?? new Exception("cancelled");
    }

    static int Connect()
    {
        if (Process.GetProcessesByName("Dualcast").Length > 0) { Say("Dualcast is running and would move the AirPods during the test. Right-click its tray icon > Quit, then run this again."); return 1; }
        string output = OutputName(); Say("PC sound goes to: " + output);
        if (output.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) < 0) Say("NOTE: that isn't the AirPods. Pick them in the taskbar's sound menu first.");
        if (CallMode()) Say("NOTE: " + CallAdvice);
        var found = Wait(WE.DeviceInformation.FindAllAsync(WA.AudioPlaybackConnection.GetDeviceSelector()), 15).ToList();
        foreach (var d in found) Say("Phone found: " + d.Name);
        if (found.Count == 0) { Say("NO PHONE: pair the iPhone with this PC first (Settings > Bluetooth & devices > Add device), then run this again."); return 2; }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--list") >= 0) return 0;
        var phone = found.FirstOrDefault(d => d.Name.IndexOf("iPhone", StringComparison.OrdinalIgnoreCase) >= 0) ?? found[0];
        foreach (var s in Sounds()) pcSounds.Add(s.Id);

        using (var c = WA.AudioPlaybackConnection.TryCreateFromId(phone.Id))
        {
            if (c == null) { Say("FAILED: Windows couldn't create a connection to " + phone.Name); return 3; }
            c.StateChanged += (s, e) => Say("Phone connection: " + s.State);
            var t = Stopwatch.StartNew(); c.Start();
            var r = Wait(c.OpenAsync(), 40);
            Say("Open: " + r.Status + " after " + t.ElapsedMilliseconds + " ms" + (r.ExtendedError != null ? "  (" + r.ExtendedError.Message.Trim() + ")" : ""));
            if (r.Status != WA.AudioPlaybackConnectionOpenResultStatus.Success)
            {
                Say(r.Status == WA.AudioPlaybackConnectionOpenResultStatus.RequestTimedOut ? "The iPhone didn't answer. Unlock it, keep it close, and run this again."
                    : r.Status == WA.AudioPlaybackConnectionOpenResultStatus.DeniedBySystem ? "Windows refused the connection." : "It failed for a reason Windows doesn't give.");
                return 3;
            }
            Say("CONNECTED. Play music on the iPhone AND a video on the PC.");
            Say("Keys:  S = one AirPod each   B = both in both ears   L = list sounds   Q = finish");
            measuring = true; var meter = new Thread(Measure) { IsBackground = true }; meter.Start();
            var next = DateTime.Now.AddSeconds(5);
            int au = Array.IndexOf(Environment.GetCommandLineArgs(), "--auto"); bool auto = au >= 0;
            var stopAt = auto ? DateTime.Now.AddSeconds(int.Parse(Environment.GetCommandLineArgs()[au + 1])) : DateTime.MaxValue;
            while (DateTime.Now < stopAt)
            {
                if (DateTime.Now > next) { next = DateTime.Now.AddSeconds(10); Say("[" + c.State + "] output " + OutputName()); List(); }
                if (auto || !Console.KeyAvailable) { Thread.Sleep(50); continue; }
                var k = Console.ReadKey(true).Key;
                if (k == ConsoleKey.S) Split();
                else if (k == ConsoleKey.B) { Both(); Say("BOTH EARS: everything back to normal"); }
                else if (k == ConsoleKey.L) List();
                else if (k == ConsoleKey.Q) break;
            }
            measuring = false; meter.Join(3000); Both();
            if (!auto) foreach (var q in new[] { "Did you hear the iPhone and the PC at the same time? ", "Any stutter or dropouts? ", "How late was the iPhone's sound (none / a bit / a lot)? ", "After disconnecting the AirPods on the iPhone, was the stutter gone / better / the same / worse? ", "Did you hear the phone's sound doubled, like an echo (yes / no)? " })
            { Console.Write(q); Log("ANSWER " + q + (Console.ReadLine() ?? "")); }
        }
        Say("Finished. The phone is disconnected from this PC's sound.");
        return 0;
    }

    // ---- "one AirPod each" checked for real: a quiet tone from this process, measured per ear
    static int SelfTest()
    {
        const int rate = 48000; int bytes = rate * 4 * 3; var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        for (int i = 0; i < rate * 3; i++) { short v = (short)(400 * Math.Sin(2 * Math.PI * 440 * i / rate)); w.Write(v); w.Write(v); }
        ms.Position = 0; int bad = 0;
        Action<string, bool> ok = (what, good) => { Say((good ? "ok    " : "FAIL  ") + what); if (!good) bad++; };
        var h = new Holes(); for (int i = 0; i < 1000; i++) h.Add(i * 5, i < 20 || (i >= 200 && i < 220) || (i >= 500 && i < 510) || i == 700 || i > 900 ? 0 : 0.1f);
        ok("counts dropouts, not the silence before and after: " + h.Count + ", " + (int)h.LostMs + " ms", h.Count == 2 && Math.Abs(h.LostMs - 150) < 1);
        var up = Enumerable.Range(0, 200).Select(i => (float)Math.Abs(Math.Sin(i * 0.7))).ToList(); var other = Enumerable.Range(0, 200).Select(i => (float)(i * 7919 % 101) / 101).ToList();
        ok("tells the same sound from a different one", Alike(up, up.Select(x => x * 0.5f).ToList()) > 0.99 && Math.Abs(Alike(up, other)) < 0.3);
        int shift; double sh = AlikeShifted(other.Concat(up).Concat(other).ToList(), Enumerable.Repeat(0.5f, 20).Concat(other).Concat(up).Concat(other).ToList().GetRange(0, 600), 5, out shift); ok("finds how much later a copy plays: " + shift + " ms", shift == 100 && sh > 0.99);
        using (var p = new System.Media.SoundPlayer(ms))
        {
            p.Play(); Thread.Sleep(900);
            var own = Sounds().FirstOrDefault(s => s.Pid == me);
            ok("this process's sound is found and is stereo", own != null && own.Get().Length >= 2); if (bad > 0) return bad;
            if (CallMode()) Say("      NOTE: " + CallAdvice);
            var was = own.Get(); Say("      measured left/right before: " + Peaks());
            Keep(own, 0); Thread.Sleep(400); var v = own.Get(); ok("left only", v[0] == was[0] && v[1] == 0); Say("      measured left/right split:  " + Peaks());
            Keep(own, 1); v = own.Get(); ok("right only, from the original volumes", v[0] == 0 && v[1] == was[1]);
            Both(); ok("put back exactly", own.Get().SequenceEqual(was) && before.Count == 0);
            p.Stop();
        }
        Say(bad == 0 ? "all passed" : bad + " FAILED"); return bad;
    }
    static int Tap()
    {
        const int rate = 48000; const int secs = 6; int bytes = rate * 4 * secs; var ms = new MemoryStream(); var w = new BinaryWriter(ms); var rnd = new Random(7);
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes); double amp = 0;
        for (int i = 0; i < rate * secs; i++) { if (i % 4800 == 0) amp = rnd.NextDouble() * 500; short v = (short)(amp * Math.Sin(2 * Math.PI * 440 * i / rate)); w.Write(v); w.Write(v); }
        ms.Position = 0; timeBeginPeriod(1);
        using (var p = new System.Media.SoundPlayer(ms))
        {
            p.Play(); Thread.Sleep(700); var all = Sounds(); var own = all.FirstOrDefault(s => s.Pid == me); if (own == null) { Say("our own sound wasn't found"); return 1; }
            var rest = all.Where(s => s != own).ToList(); var a = new List<float>(); var b = rest.Select(x => new List<float>()).ToList(); var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 4800) { float v; own.Meter.GetPeakValue(out v); a.Add(v); for (int i = 0; i < rest.Count; i++) { rest[i].Meter.GetPeakValue(out v); b[i].Add(v); } Thread.Sleep(5); }
            Say("our pattern: average level " + a.Average().ToString("0.0000"));
            for (int i = 0; i < rest.Count; i++) Say("  " + rest[i].Name + ": follows it " + Alike(a, b[i]).ToString("0.00") + ", average level " + b[i].Average().ToString("0.0000"));
        }
        timeEndPeriod(1); return 0;
    }
    static string Peaks() { var m = new float[2]; for (int i = 0; i < 10; i++) { var v = OutputPeaks(); for (int c = 0; c < 2 && c < v.Length; c++) m[c] = Math.Max(m[c], v[c]); Thread.Sleep(20); } return m[0].ToString("0.0000") + " / " + m[1].ToString("0.0000"); }

    static void Log(string m) { try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hearboth.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + m + Environment.NewLine); } catch { } }
    static void Say(string m) { Console.WriteLine(m); Log(m); }

    [MTAThread]
    static int Main(string[] args)
    {
        // Windows remembers per-app volumes, so the ears are put back on every way out, closing the window included.
        AppDomain.CurrentDomain.ProcessExit += delegate { try { Both(); } catch { } };
        Console.CancelKeyPress += delegate { try { Both(); } catch { } };
        closing = delegate { try { Both(); } catch { } return false; }; SetConsoleCtrlHandler(closing, true);
        try
        {
            if (args.Contains("--selftest")) return SelfTest();
            if (args.Contains("--tap")) return Tap();
            if (args.Contains("--reset")) { foreach (var s in Sounds()) s.Set(s.Get().Select(x => 1f).ToArray()); Say("Every app is back in both ears."); return 0; }
            int r = Connect();
            if (!Console.IsInputRedirected && !args.Contains("--list") && !args.Contains("--auto")) { Console.WriteLine("Press any key to close."); Console.ReadKey(true); }
            return r;
        }
        catch (Exception ex) { Say("FAILED: " + ex); if (!Console.IsInputRedirected && !args.Contains("--auto")) Console.ReadKey(true); return 9; }
    }
    delegate bool CtrlHandler(int type); static CtrlHandler closing;
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(CtrlHandler h, bool add);
}
