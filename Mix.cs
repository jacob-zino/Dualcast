// Mix.cs - Hear both: the iPhone plays through this PC while the PC plays to the AirPods.
//   On:   the AirPods come to this PC first, then Windows connects to the iPhone as if this PC were a Bluetooth speaker.
//   While it's on, nothing hands the AirPods back by itself (MixOn is checked in Tick, QuietTick and ShareTick).
//   Off:  when you switch it off, send the AirPods back, change pair, quit, or either device goes away.
//   "One AirPod each" keeps the iPhone in the left ear and this PC in the right. Windows remembers an app's left/right
//   volume after the app closes, so what it was is kept in ears.txt until it has been put back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using WE = global::Windows.Devices.Enumeration;
using WM = global::Windows.Media.Audio;

partial class App
{
    int mixStep;                                    // 0 off, 1 bringing the AirPods here, 2 connecting the iPhone, 3 on
    volatile int mixGen; bool mixAsked, mixEach; string mixMac;
    DateTime mixSince = DateTime.MinValue, mixHere = DateTime.MinValue, mixNoteUntil = DateTime.MinValue; string mixNote;
    WM.AudioPlaybackConnection phone; string phoneId; Task mixClosing;
    readonly object phoneLock = new object();       // one connect or disconnect at a time
    internal readonly List<string> mixDid = new List<string>();     // self-test: what would have been done
    bool MixOn { get { return mixStep != 0; } }
    string EarsPath { get { return Path.Combine(dir, "ears.txt"); } }

    // What the next moment calls for: "phone" connect the iPhone, "nopods" they never came, "gone" they left, or nothing.
    internal static string MixNext(int step, bool here, bool audio, double inStep, double goneFor)
    {
        if (step == 1) return here && audio ? "phone" : inStep > 20 ? "nopods" : "";
        return step != 0 && !here && goneFor > 3 ? "gone" : "";
    }
    internal static bool MayHandBack(bool auto, bool here, bool busy, bool pinned, bool twoHost, bool mix) { return auto && here && !busy && !pinned && !twoHost && !mix; }

    internal static string PhoneProblem(string status)
    {
        return status == "nophone" ? "Pair your iPhone with this PC first"
            : status == "RequestTimedOut" ? "Unlock your iPhone, then try again"
            : status == "DeniedBySystem" ? "Windows refused the iPhone \u00B7 try again" : "Couldn't connect the iPhone \u00B7 try again";
    }

    void ToggleMix()
    {
        if (MixOn) { EndMix("you switched it off", null); return; }
        if (mac == "") { MixNote("Pair your AirPods with this PC first"); return; }
        if (bt != Bt.Ok) { MixNote("Turn on Bluetooth first"); return; }
        if (settingUp) { MixNote("Finish setting up the new AirPods first"); return; }
        mixGen++; mixStep = 1; mixAsked = false; mixMac = mac; mixSince = mixHere = DateTime.Now; mixNoteUntil = DateTime.MinValue;
        Log("hear both: starting"); ShowMix();
    }

    void ShowMix() { RefreshTray(); RenderPopup(); if (!testing) popup.ShowNear(!Popup.FullScreenBusy(), 6); }
    void MixNote(string text) { mixNote = text; mixNoteUntil = DateTime.Now.AddSeconds(10); Log("hear both: " + text); ShowMix(); }

    // From Tick, about three times a second.
    void MixTick(DateTime now, bool here)
    {
        if (!MixOn) return;
        if (mac != mixMac) { EndMix("another pair was picked", null); return; }
        if (here) mixHere = now;
        if (mixStep == 1 && !here && !mixAsked && !busyAct) { mixAsked = true; if (testing) mixDid.Add("take"); else Act(true, "manual"); }
        string next = MixNext(mixStep, here, podsActive, (now - mixSince).TotalSeconds, (now - mixHere).TotalSeconds);
        if (next == "phone")
        {
            mixStep = 2; mixSince = now; int gen = mixGen; ShowMix();
            if (testing) mixDid.Add("open"); else Task.Run(() => OpenPhone(gen));
        }
        else if (next == "nopods") EndMix("the AirPods didn't come over", "Your AirPods didn't come over \u00B7 try again");
        else if (next == "gone") EndMix("the AirPods left this PC", "Hear both is off \u00B7 AirPods left this PC");
    }

    void OpenPhone(int gen)
    {
        string status = "UnknownFailure", id = null; WM.AudioPlaybackConnection c = null;
        lock (phoneLock)
        {
            if (gen != mixGen) return;
            // The hand-over service holds back connections to other devices while the AirPods are linked: lifted for this only.
            bool lifted = link != null && link.SendLine("pairing 45");
            try
            {
                var all = Finish(WE.DeviceInformation.FindAllAsync(WM.AudioPlaybackConnection.GetDeviceSelector()), 8).ToList();
                var d = all.FirstOrDefault(x => x.Name.IndexOf("iPhone", StringComparison.OrdinalIgnoreCase) >= 0) ?? all.FirstOrDefault();
                if (d == null) status = "nophone";
                else
                {
                    id = d.Id; c = WM.AudioPlaybackConnection.TryCreateFromId(id);
                    if (c != null)
                    {
                        c.Start();
                        var r = Finish(c.OpenAsync(), 30); status = r.Status.ToString();
                        if (r.ExtendedError != null) Log("hear both: " + r.ExtendedError.Message.Trim());
                    }
                }
            }
            catch (TimeoutException) { status = "RequestTimedOut"; }
            catch (Exception ex) { Log("hear both: " + ex.Message); }
            finally { if (lifted) link.SendLine("pairing 0"); }
            if (status != "Success" || gen != mixGen) { ClosePhone(c, id); c = null; }
        }
        ui.BeginInvoke(new Action(() => PhoneOpened(gen, status, c, id)));
    }

    void PhoneOpened(int gen, string status, WM.AudioPlaybackConnection c, string id)
    {
        if (gen != mixGen) { if (c != null) Task.Run(() => { lock (phoneLock) ClosePhone(c, id); }); return; }     // switched off meanwhile
        Log("hear both: iPhone " + status);
        if (status != "Success") { EndMix("no iPhone", PhoneProblem(status)); return; }
        phone = c; phoneId = id; mixStep = 3; mixSince = DateTime.Now;
        if (c != null)
        {
            Action left = () => { if (gen == mixGen) EndMix("the iPhone disconnected", "Hear both is off \u00B7 iPhone disconnected"); };
            c.StateChanged += (s, e) => { if (s.State == WM.AudioPlaybackConnectionState.Closed) ui.BeginInvoke(left); };
            if (c.State == WM.AudioPlaybackConnectionState.Closed) { left(); return; }
        }
        if (!testing) { var t = new Thread(() => MixLoop(gen)) { IsBackground = true, Name = "hear-both" }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }
        ShowMix();
    }

    void EndMix(string why, string note)
    {
        if (!MixOn) return;
        mixStep = 0; mixGen++; lastSound = DateTime.Now;           // the ordinary hand-back starts counting from here
        var c = phone; string id = phoneId; phone = null; phoneId = null;
        Log("hear both: off (" + why + ")");
        if (testing) mixDid.Add("close"); else mixClosing = Task.Run(() => { AudioActivity.BothEars(EarsPath); if (c != null) lock (phoneLock) ClosePhone(c, id); });
        if (note != null) MixNote(note); else { RefreshTray(); RenderPopup(); }
    }

    // Letting go of the connection doesn't always stop the iPhone's sound, so check, and disconnect it the way AirPods are.
    void ClosePhone(WM.AudioPlaybackConnection c, string id)
    {
        try { if (c != null) c.Dispose(); } catch (Exception ex) { Log("hear both: closing: " + ex.Message); }
        if (c == null || id == null) return;
        for (int i = 0; i < 10 && AudioActivity.PhoneHere(); i++) Thread.Sleep(200);
        if (AudioActivity.PhoneHere()) Log("hear both: iPhone was still playing here, disconnecting it: " + Native.KsAll(new List<string> { id }, false));
    }

    void QuitMix()
    {
        EndMix("closed", null);
        try { if (mixClosing != null) mixClosing.Wait(5000); } catch { }
    }

    // While it's on: which ear, and a look at how busy the radio is (a full queue is what stutter looks like from here).
    void MixLoop(int gen)
    {
        DateTime radioAt = DateTime.Now.AddSeconds(5); string said = null;
        while (gen == mixGen && !quitting)
        {
            try
            {
                string now = "both ears";
                if (!mixEach) AudioActivity.BothEars(EarsPath);
                else if (OutputChannels(podsEp) == 1) { AudioActivity.BothEars(EarsPath); now = "both ears: an app is using the AirPods' microphone, so they're mono"; }
                else now = AudioActivity.OneEach(EarsPath) ? "one AirPod each" : "waiting for the iPhone's sound";
                if (now != said) { said = now; Log("hear both: " + now); }
                if (DateTime.Now > radioAt) { radioAt = DateTime.Now.AddSeconds(30); double jam = RadioFull(); if (jam >= 2) Log("hear both: radio nearly full " + jam.ToString("0") + "% of the time (may stutter)"); }
            }
            catch (Exception ex) { Log("hear both: " + ex.Message); Thread.Sleep(5000); }
            for (int i = 0; i < 5 && gen == mixGen; i++) Thread.Sleep(200);
        }
        if (gen != mixGen) AudioActivity.BothEars(EarsPath);        // in case the last round overlapped with switching off
    }

    // % of two seconds in which the adapter had 3 or fewer of its (usually 8) buffers free
    static double RadioFull()
    {
        var names = new System.Diagnostics.PerformanceCounterCategory("Bluetooth Radio").GetInstanceNames(); if (names.Length == 0) return 0;
        using (var c = new System.Diagnostics.PerformanceCounter("Bluetooth Radio", "Classic ACL write credits", names[0], true))
        {
            int full = 0, n = 0; var t = System.Diagnostics.Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 2000) { n++; if (c.RawValue <= 3) full++; Thread.Sleep(10); }
            return 100.0 * full / n;
        }
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeterChannels { void GetPeakValue(out float p); void GetMeteringChannelCount(out int n); }
    static int OutputChannels(string ep) { int n = 0; var m = ep == null ? null : AudioRouting.Meter(ep) as IMeterChannels; if (m != null) m.GetMeteringChannelCount(out n); return n; }

    // The card's first line, when Hear both has something to say.
    bool MixStatus(out string text, out Color dot)
    {
        text = null; dot = Color.FromRgb(255, 204, 0);
        if (DateTime.Now < mixNoteUntil) { text = mixNote; dot = Color.FromRgb(255, 159, 10); return true; }
        if (mixStep == 1) text = "Hear both \u00B7 bringing your AirPods\u2026";
        else if (mixStep == 2) text = "Hear both \u00B7 connecting your iPhone\u2026";
        else if (mixStep == 3 && DateTime.Now >= eventUntil) { text = mixEach ? "Left: iPhone \u00B7 Right: this PC" : "Hearing your iPhone and this PC"; dot = Color.FromRgb(52, 199, 89); }
        return text != null;
    }
}

static partial class AudioActivity
{
    [ComImport, Guid("1C158861-B533-4B30-B1CF-E853E51C59B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChannelAudioVolume { void GetChannelCount(out int n); void SetChannelVolume(int ch, float v, IntPtr ctx); void GetChannelVolume(int ch, out float v); }

    static readonly object earLock = new object();
    static Dictionary<string, float[]> earsWas;                    // app -> its volume per channel before it was moved to one ear

    // Windows plays the phone from a service, under a name like "Microphone (Sam's iPhone A2DP SNK)".
    static bool IsPhone(IAudioSessionControl2 s) { IntPtr p; s.GetDisplayName(out p); return TakeString(p).Contains("A2DP SNK"); }
    public static bool PhoneHere()
    {
        foreach (var s in Sessions()) try { int st; s.GetState(out st); if (st == 1 && IsPhone(s)) return true; } catch { }
        return false;
    }

    internal static string EarLine(string id, float[] v) { return string.Join(",", v.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))) + "|" + id; }
    internal static Dictionary<string, float[]> ReadEars(IEnumerable<string> lines)
    {
        var d = new Dictionary<string, float[]>();
        foreach (var l in lines)
            try { int i = l.IndexOf('|'); if (i > 0) d[l.Substring(i + 1)] = l.Substring(0, i).Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); } catch { }
        return d;
    }
    internal static float[] OneEar(float[] was, int ear) { return was.Select((x, i) => i == ear ? x : 0f).ToArray(); }

    static void LoadEars(string file)
    {
        if (earsWas != null) return;
        try { earsWas = File.Exists(file) ? ReadEars(File.ReadAllLines(file)) : new Dictionary<string, float[]>(); } catch { earsWas = new Dictionary<string, float[]>(); }
    }
    static void SaveEars(string file)
    {
        if (earsWas.Count == 0) File.Delete(file); else File.WriteAllLines(file, earsWas.Select(e => EarLine(e.Key, e.Value)).ToArray());
    }
    static float[] Volumes(IChannelAudioVolume c) { int n; c.GetChannelCount(out n); var v = new float[n]; for (int i = 0; i < n; i++) c.GetChannelVolume(i, out v[i]); return v; }
    static void SetVolumes(IChannelAudioVolume c, float[] now, float[] to) { for (int i = 0; i < now.Length && i < to.Length; i++) if (Math.Abs(now[i] - to[i]) > 0.001f) c.SetChannelVolume(i, to[i], IntPtr.Zero); }

    // The phone left, everything else right, apps that started since included. False while the phone isn't playing here.
    public static bool OneEach(string file)
    {
        lock (earLock)
        {
            LoadEars(file); var all = Sessions().ToList();
            if (!all.Any(s => { try { return IsPhone(s); } catch { return false; } })) return false;
            foreach (var s in all)
                try
                {
                    var c = (IChannelAudioVolume)s; var now = Volumes(c); if (now.Length < 2) continue;
                    IntPtr ip; s.GetSessionIdentifier(out ip); string id = TakeString(ip);
                    if (!earsWas.ContainsKey(id)) { earsWas[id] = now; SaveEars(file); }      // on disk before anything changes
                    SetVolumes(c, now, OneEar(earsWas[id], IsPhone(s) ? 0 : 1));
                }
                catch { }
            return true;
        }
    }

    // Everything back in both ears. An app that isn't running stays on the list until it's seen again.
    public static void BothEars(string file)
    {
        lock (earLock)
        {
            LoadEars(file); if (earsWas.Count == 0) return;
            var done = new HashSet<string>();
            foreach (var s in Sessions())
                try
                {
                    IntPtr ip; s.GetSessionIdentifier(out ip); string id = TakeString(ip); float[] was; if (!earsWas.TryGetValue(id, out was)) continue;
                    var c = (IChannelAudioVolume)s; SetVolumes(c, Volumes(c), was); done.Add(id);
                }
                catch { }
            foreach (var id in done) earsWas.Remove(id);
            if (done.Count > 0) try { SaveEars(file); } catch { }
        }
    }
}
