using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LecturePlayer
{
    // ---------------------------------------------------------------------
    // libvlc bindings + discovery
    // ---------------------------------------------------------------------
    static class Vlc
    {
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr libvlc_new(int argc, IntPtr[] argv);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_release(IntPtr inst);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr libvlc_media_new_path(IntPtr inst, IntPtr path);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_release(IntPtr media);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr libvlc_media_player_new_from_media(IntPtr media);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_player_release(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_media_player_play(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_player_stop(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_player_set_pause(IntPtr mp, int doPause);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern bool libvlc_media_player_is_playing(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern long libvlc_media_player_get_time(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_player_set_time(IntPtr mp, long ms);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern long libvlc_media_player_get_length(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_media_player_set_rate(IntPtr mp, float rate);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_media_player_get_state(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_set_volume(IntPtr mp, int vol);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_set_mute(IntPtr mp, int mute);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_get_mute(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_set_track(IntPtr mp, int track);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_get_track(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int libvlc_audio_get_volume(IntPtr mp);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_media_add_option(IntPtr media, IntPtr option);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_video_set_format_callbacks(IntPtr mp, FormatCb fmt, CleanupCb cleanup);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void libvlc_video_set_callbacks(IntPtr mp, LockCb lockCb, UnlockCb unlockCb, DisplayCb displayCb, IntPtr opaque);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetDllDirectory(string path);
        [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr libvlc_get_version();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FormatCb(IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, IntPtr pitches, IntPtr lines);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void CleanupCb(IntPtr opaque);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void LockCb(IntPtr opaque, IntPtr planes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void UnlockCb(IntPtr opaque, IntPtr picture, IntPtr planes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void DisplayCb(IntPtr opaque, IntPtr picture);

        public static IntPtr Instance = IntPtr.Zero;
        public static string Dir = null;

        public static string Find()
        {
            List<string> cands = new List<string>();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            cands.Add(Path.Combine(baseDir, "vlc"));
            cands.Add(@"C:\Program Files (x86)\VideoLAN\VLC");
            cands.Add(@"C:\Program Files\VideoLAN\VLC");
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\VideoLAN\VLC", "InstallDir", null);
                if (v is string) cands.Add((string)v);
                v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\VideoLAN\VLC", "InstallDir", null);
                if (v is string) cands.Add((string)v);
            }
            catch { }
            foreach (string c in cands)
            {
                try
                {
                    if (string.IsNullOrEmpty(c)) continue;
                    if (File.Exists(Path.Combine(c, "libvlc.dll")) && Directory.Exists(Path.Combine(c, "plugins"))) return c;
                }
                catch { }
            }
            return null;
        }

        public static bool Start(out string err)
        {
            err = null;
            if (Instance != IntPtr.Zero) return true;
            Dir = Find();
            if (Dir == null) { err = "找不到 VLC（需要 libvlc.dll 与 plugins 目录）。请安装 VLC，或把整个 VLC 文件夹拷到本程序旁边的 vlc 子目录里。"; return false; }
            try
            {
                SetDllDirectory(Dir);
                Environment.SetEnvironmentVariable("VLC_PLUGIN_PATH", Path.Combine(Dir, "plugins"));
                IntPtr[] args = new IntPtr[] { Utf8("--no-video-title-show"), Utf8("--no-osd"), Utf8("--quiet") };
                Instance = libvlc_new(args.Length, args);
                if (Instance == IntPtr.Zero) { err = "libvlc 初始化失败（" + Dir + "）"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                err = "加载 libvlc 失败：" + ex.Message
                    + "\n目录：" + Dir
                    + "\n\n本程序是 32 位版本，只能加载 32 位 VLC 3.x。"
                    + "\n如果电脑上装的是 64 位 VLC，请另外放一份 32 位 VLC 到本程序旁边的 vlc 文件夹里。";
                return false;
            }
        }

        public static IntPtr Utf8(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s + "\0");
            IntPtr p = Marshal.AllocHGlobal(b.Length);
            Marshal.Copy(b, 0, p, b.Length);
            return p;
        }
    }

    // ---------------------------------------------------------------------
    // one video surface: libvlc -> WriteableBitmap
    // ---------------------------------------------------------------------
    class VlcPlayer : IDisposable
    {
        public Image View;
        IntPtr media = IntPtr.Zero, mp = IntPtr.Zero;
        Vlc.FormatCb fmtCb; Vlc.CleanupCb cleanCb; Vlc.LockCb lockCb; Vlc.UnlockCb unlockCb; Vlc.DisplayCb dispCb;

        GCHandle backPin;
        IntPtr backPtr = IntPtr.Zero;
        int bufLen;
        byte[] front;
        object sync = new object();
        WriteableBitmap wb;
        int reqW, reqH;
        bool renderQueued;
        bool noAudio;
        Dispatcher disp;
        public int Width, Height;

        public VlcPlayer(int maxW, int maxH) : this(maxW, maxH, false) { }

        public VlcPlayer(int maxW, int maxH, bool noAudio)
        {
            this.noAudio = noAudio;
            reqW = maxW; reqH = maxH;
            disp = Dispatcher.CurrentDispatcher;
            View = new Image();
            View.Stretch = Stretch.Uniform;
            View.HorizontalAlignment = HorizontalAlignment.Stretch;
            View.VerticalAlignment = VerticalAlignment.Stretch;
            fmtCb = OnFormat; cleanCb = OnCleanup; lockCb = OnLock; unlockCb = OnUnlock; dispCb = OnDisplay;
        }

        public string Open(string path)
        {
            Close();
            byte[] p = Encoding.UTF8.GetBytes(path + "\0");
            IntPtr pp = Marshal.AllocHGlobal(p.Length);
            Marshal.Copy(p, 0, pp, p.Length);
            try
            {
                media = Vlc.libvlc_media_new_path(Vlc.Instance, pp);
            }
            finally { Marshal.FreeHGlobal(pp); }
            if (media == IntPtr.Zero) return "无法打开文件";
            if (noAudio)
            {
                // 彻底不让这一路建音频输出（比运行时 mute 可靠得多）
                IntPtr opt = Vlc.Utf8(":no-audio");
                try { Vlc.libvlc_media_add_option(media, opt); }
                finally { Marshal.FreeHGlobal(opt); }
            }
            mp = Vlc.libvlc_media_player_new_from_media(media);
            if (mp == IntPtr.Zero) return "无法创建播放器";
            Vlc.libvlc_video_set_format_callbacks(mp, fmtCb, cleanCb);
            Vlc.libvlc_video_set_callbacks(mp, lockCb, unlockCb, dispCb, IntPtr.Zero);
            int rc = Vlc.libvlc_media_player_play(mp);
            if (rc != 0) return "播放失败 (rc=" + rc + ")";
            return null;
        }

        public void Close()
        {
            if (mp != IntPtr.Zero)
            {
                try { Vlc.libvlc_media_player_stop(mp); } catch { }
                try { Vlc.libvlc_media_player_release(mp); } catch { }
                mp = IntPtr.Zero;
            }
            if (media != IntPtr.Zero)
            {
                try { Vlc.libvlc_media_release(media); } catch { }
                media = IntPtr.Zero;
            }
        }

        public bool Ready { get { return mp != IntPtr.Zero; } }
        public long Length { get { return mp == IntPtr.Zero ? 0 : Vlc.libvlc_media_player_get_length(mp); } }
        public long Time
        {
            get { return mp == IntPtr.Zero ? 0 : Vlc.libvlc_media_player_get_time(mp); }
            set { if (mp != IntPtr.Zero) Vlc.libvlc_media_player_set_time(mp, value); }
        }
        public int State { get { return mp == IntPtr.Zero ? 0 : Vlc.libvlc_media_player_get_state(mp); } }
        public void Play() { if (mp != IntPtr.Zero) Vlc.libvlc_media_player_set_pause(mp, 0); }
        public void Pause() { if (mp != IntPtr.Zero) Vlc.libvlc_media_player_set_pause(mp, 1); }
        public void SetRate(double r) { if (mp != IntPtr.Zero) Vlc.libvlc_media_player_set_rate(mp, (float)r); }
        public void SetMute(bool m) { if (mp != IntPtr.Zero) Vlc.libvlc_audio_set_mute(mp, m ? 1 : 0); }
        public void SetVolume(int v) { if (mp != IntPtr.Zero) Vlc.libvlc_audio_set_volume(mp, v); }
        public void SetAudioTrack(int id) { if (mp != IntPtr.Zero) Vlc.libvlc_audio_set_track(mp, id); }
        public int AudioTrack { get { return mp == IntPtr.Zero ? -1 : Vlc.libvlc_audio_get_track(mp); } }
        public int MuteState { get { return mp == IntPtr.Zero ? -1 : Vlc.libvlc_audio_get_mute(mp); } }
        public int Volume { get { return mp == IntPtr.Zero ? -1 : Vlc.libvlc_audio_get_volume(mp); } }

        int OnFormat(IntPtr opaque, IntPtr chroma, ref uint w, ref uint h, IntPtr pitches, IntPtr lines)
        {
            uint vw = w, vh = h;
            double s = Math.Min((double)reqW / vw, (double)reqH / vh);
            if (s > 1.0) s = 1.0;
            uint nw = (uint)Math.Max(2, ((int)Math.Round(vw * s)) & ~1);
            uint nh = (uint)Math.Max(2, ((int)Math.Round(vh * s)) & ~1);
            w = nw; h = nh;
            Marshal.WriteByte(chroma, 0, (byte)'R');
            Marshal.WriteByte(chroma, 1, (byte)'V');
            Marshal.WriteByte(chroma, 2, (byte)'3');
            Marshal.WriteByte(chroma, 3, (byte)'2');
            Marshal.WriteByte(chroma, 4, 0);
            Marshal.WriteInt32(pitches, 0, (int)(nw * 4));
            Marshal.WriteInt32(lines, 0, (int)nh);
            for (int i = 1; i < 4; i++) { Marshal.WriteInt32(pitches, i * 4, 0); Marshal.WriteInt32(lines, i * 4, 0); }

            lock (sync)
            {
                if (backPin.IsAllocated) backPin.Free();
                bufLen = (int)(nw * nh * 4);
                byte[] back = new byte[bufLen];
                backPin = GCHandle.Alloc(back, GCHandleType.Pinned);
                backPtr = backPin.AddrOfPinnedObject();
                front = new byte[bufLen];
                Width = (int)nw; Height = (int)nh;
            }
            uint ww = nw, hh = nh;
            disp.BeginInvoke(new Action(delegate
            {
                wb = new WriteableBitmap((int)ww, (int)hh, 96, 96, PixelFormats.Bgra32, null);
                View.Source = wb;
            }));
            return 1;
        }

        void OnCleanup(IntPtr opaque)
        {
            lock (sync) { if (backPin.IsAllocated) { backPin.Free(); backPtr = IntPtr.Zero; } }
        }

        void OnLock(IntPtr opaque, IntPtr planes)
        {
            Marshal.WriteIntPtr(planes, 0, backPtr);
        }

        void OnUnlock(IntPtr opaque, IntPtr picture, IntPtr planes)
        {
            lock (sync)
            {
                if (front == null || backPtr == IntPtr.Zero || front.Length != bufLen) return;
                Marshal.Copy(backPtr, front, 0, bufLen);
            }
            if (!renderQueued)
            {
                renderQueued = true;
                disp.BeginInvoke(new Action(Render));
            }
        }

        void OnDisplay(IntPtr opaque, IntPtr picture) { }

        void Render()
        {
            renderQueued = false;
            WriteableBitmap b = wb;
            if (b == null) return;
            lock (sync)
            {
                if (front == null || Width <= 0) return;
                try { b.WritePixels(new Int32Rect(0, 0, Width, Height), front, Width * 4, 0); }
                catch { }
            }
        }

        public void Dispose()
        {
            Close();
            lock (sync) { if (backPin.IsAllocated) backPin.Free(); backPtr = IntPtr.Zero; }
            GC.SuppressFinalize(this);
        }
    }
}
