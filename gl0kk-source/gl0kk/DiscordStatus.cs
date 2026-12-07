// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK 1.4.6 (the owner on 7 December 2026: while one plays, Discord says "Playing GL0KK Port"): Discord's Rich
// Presence while the game runs. The Discord app on this PC is told through its local pipe (discord-ipc-0 to 9, the
// way Discord documents for Rich Presence): a handshake with the application "GL0KK Port" (registered by the owner in
// Discord's developer portal; its name is the "Playing ..." line, its art asset "gl0kk" the picture), then the
// activity: GL0KK's version, the frame rate (the start page's estimate until GL0KK has measured half a minute of the
// game; the owner at 17:52: "fps"), the time played and a button to GL0KK's Discord (Discord shows such buttons to
// the others only, not to the player himself). When the game ends the pipe is closed, and Discord takes the activity
// away. All of it on a thread of its own, each step with a short timeout: without Discord nothing happens and nothing
// waits (a pipe that is not there is seen at once, without the busy wait of NamedPipeClientStream.Connect); a Discord
// opened later gets the activity within half a minute. Switch: System page, "Discord status" (store key
// discord_status, on by default; not shown while AppId is empty).
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Foxhound;

namespace GL0KK
{
    static class DiscordStatus
    {
        /// The Application ID of "GL0KK Port" in Discord's developer portal (empty: nothing is done, no switch). From the
        /// owner, 7 December 2026, 18:06.
        public const string AppId = "1579543048034197696";
        /// The picture: the name of an art asset of that application (Rich Presence, Art Assets in the portal).
        public const string Picture = "gl0kk";
        /// The button under the activity: GL0KK's Discord (Dash.Discord, as on the start page).
        public const string ButtonLabel = "GL0KK Discord";
        /// The pipes' name without its number (tests: another one).
        public static string PipePrefix = "discord-ipc-";
        /// How long connecting to one pipe and one frame sent or answered may take; how often the activity is sent again
        /// (with the frame rate of then; Discord takes up to 5 in 20 seconds); how long until the next try after no Discord
        /// or a lost pipe (ten times that after a refusal).
        public static int ConnectMs = 300, WaitMs = 3000, AgainMs = 30000, RetryMs = 30000;
        /// What happened last, for the game's log and the tests: "shown", "no Discord", "refused: ...", "error: ...",
        /// "closed: ...", "lost: ...", "stopped", "no application id".
        public static volatile string Last = "";

        static readonly object gate = new object();
        static int generation;
        static NamedPipeClientStream current;
        /// The line under the version (the frame rate), sent with the activity's next sending.
        static volatile string stateLine = "";
        static readonly Regex ReadyEvent = new Regex("\"evt\"\\s*:\\s*\"READY\""), ErrorEvent = new Regex("\"evt\"\\s*:\\s*\"ERROR\"");

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WaitNamedPipe(string name, int timeout);

        /// Whether GL0KK has its application at Discord (else the switch is not shown and Start does nothing).
        public static bool Usable { get { return AppId.Length > 0; } }

        public static bool On(Store s) { return s.Get("discord_status", "on") != "off"; }

        /// The game started: the activity is shown until Stop (again within half a minute if Discord opens or restarts);
        /// `state`: its first line under the version (the estimate of the frame rate; "": none).
        public static void Start(string details, DateTime startedUtc, string state) { StartWith(AppId, details, startedUtc, state); }

        public static void StartWith(string id, string details, DateTime startedUtc) { StartWith(id, details, startedUtc, ""); }

        public static void StartWith(string id, string details, DateTime startedUtc, string state)
        {
            if (string.IsNullOrEmpty(id)) { Last = "no application id"; return; }
            int gen;
            lock (gate)
            {
                gen = ++generation;
                Close(ref current);
                Last = "";
                stateLine = state ?? "";
                Monitor.PulseAll(gate);
            }
            Thread t = new Thread(delegate() { Run(gen, id, details, startedUtc); });
            t.IsBackground = true;
            t.Name = "GL0KK Discord status";
            t.Start();
        }

        /// The line under the version from now on (the frame rate measured): Discord gets it with the next sending.
        public static void SetState(string state) { stateLine = state ?? ""; }

        public static string State { get { return stateLine; } }

        /// The frame rate as the line under the version: as on the screen ("48 fps", "96 fps with frame generation"); an
        /// estimate to 5, as the start page shows it, with "about" and "(estimate)"; "" without a number.
        public static string FpsLine(double fps, double shownPerFrame, bool estimate)
        {
            if (double.IsNaN(fps) || double.IsInfinity(fps) || fps < 1) return "";
            return (estimate ? "about " : "") + Dash.Fps(fps, estimate) + " fps" + (shownPerFrame > 1.05 ? " with frame generation" : "")
                + (estimate ? " (estimate)" : "");
        }

        /// The game ended (or the switch went off): the pipe is closed, Discord takes the activity away.
        public static void Stop()
        {
            lock (gate)
            {
                generation++;
                Close(ref current);
                Last = "stopped";
                Monitor.PulseAll(gate);
            }
        }

        /// `text` into Last while run `gen` is still the one wanted (an old run says nothing after Stop or a new Start).
        static void Note(int gen, string text)
        {
            lock (gate) { if (gen == generation) Last = text; }
        }

        public static string ActivityJson(string details, DateTime startedUtc) { return ActivityJson(details, startedUtc, ""); }

        /// The activity: a line under "Playing GL0KK Port" (`details`), a second one (`state`, left out when shorter than
        /// Discord's 2 characters), the time played since `startedUtc`, the picture and the button to GL0KK's Discord.
        public static string ActivityJson(string details, DateTime startedUtc, string state)
        {
            long start = (long)(startedUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            StringBuilder b = new StringBuilder();
            b.Append("{\"details\":\"").Append(Esc(details)).Append('"');
            if (state != null && state.Length >= 2) b.Append(",\"state\":\"").Append(Esc(state)).Append('"');
            b.Append(",\"timestamps\":{\"start\":").Append(start.ToString(CultureInfo.InvariantCulture)).Append('}');
            b.Append(",\"assets\":{\"large_image\":\"").Append(Picture).Append("\",\"large_text\":\"GL0KK\"}");
            b.Append(",\"buttons\":[{\"label\":\"").Append(Esc(ButtonLabel)).Append("\",\"url\":\"").Append(Esc(Dash.Discord)).Append("\"}]");
            b.Append(",\"instance\":false}");
            return b.ToString();
        }

        public static string Esc(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.ToString();
        }

        static void Run(int gen, string id, string details, DateTime startedUtc)
        {
            int pid;
            using (Process me = Process.GetCurrentProcess()) pid = me.Id;
            while (Live(gen))
            {
                NamedPipeClientStream pipe = Connect();
                if (pipe == null)
                {
                    Note(gen, "no Discord");
                    if (!Sleep(gen, RetryMs)) break;
                    continue;
                }
                lock (gate)
                {
                    if (gen != generation) { pipe.Dispose(); break; }
                    current = pipe;
                }
                int wait = RetryMs;
                try
                {
                    Write(pipe, 0, "{\"v\":1,\"client_id\":\"" + Esc(id) + "\"}");
                    string[] ready = Next(pipe);
                    if (ready[0] != "1" || !ReadyEvent.IsMatch(ready[1]))
                    {
                        // (an unknown application: Discord answers with its frame for closing, opcode 2, and closes)
                        Note(gen, "refused: " + Short(ready[1]));
                        wait = RetryMs * 10;
                    }
                    else
                        while (Live(gen))
                        {
                            // (sent again every half minute, with the frame rate of then: the time played goes on from the
                            // same start; a Discord closed meanwhile breaks the pipe here)
                            Write(pipe, 1, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + pid.ToString(CultureInfo.InvariantCulture)
                                + ",\"activity\":" + ActivityJson(details, startedUtc, stateLine) + "},\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\"}");
                            string[] answer = Next(pipe);
                            if (answer[0] == "2") { Note(gen, "closed: " + Short(answer[1])); break; }
                            Note(gen, ErrorEvent.IsMatch(answer[1]) ? "error: " + Short(answer[1]) : "shown");
                            if (!Sleep(gen, AgainMs)) break;
                        }
                }
                catch (Exception e)
                {
                    Note(gen, "lost: " + e.GetType().Name);
                }
                lock (gate)
                {
                    if (current == pipe) current = null;
                }
                try { pipe.Dispose(); } catch (Exception) { }
                if (!Sleep(gen, wait)) break;
            }
        }

        static bool Live(int gen) { lock (gate) return gen == generation; }

        /// Waits up to `ms` (Stop or a new Start ends it at once); true while this run is still the one wanted.
        static bool Sleep(int gen, int ms)
        {
            lock (gate)
            {
                if (gen != generation) return false;
                Monitor.Wait(gate, ms);
                return gen == generation;
            }
        }

        static void Close(ref NamedPipeClientStream p)
        {
            if (p == null) return;
            try { p.Dispose(); } catch (Exception) { }
            p = null;
        }

        /// The first of the pipes 0 to 9 that takes the connection; null if none. Only pipes that are there are tried:
        /// NamedPipeClientStream.Connect would spin a CPU core for its whole timeout waiting for one that is not.
        public static NamedPipeClientStream Connect()
        {
            for (int i = 0; i < 10; i++)
            {
                string name = PipePrefix + i.ToString(CultureInfo.InvariantCulture);
                if (!There(name)) continue;
                NamedPipeClientStream p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                try { p.Connect(ConnectMs); return p; }
                catch (Exception) { p.Dispose(); }
            }
            return null;
        }

        /// Whether the pipe exists (WaitNamedPipe answers at once with error 2 for one that does not; 121: there, busy).
        static bool There(string name)
        {
            if (WaitNamedPipe(@"\\.\pipe\" + name, 1)) return true;
            return Marshal.GetLastWin32Error() != 2;
        }

        /// A frame: its opcode and its length (both 32-bit, little-endian), then the JSON, sent in one piece.
        public static byte[] Frame(int op, string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] all = new byte[8 + body.Length];
            BitConverter.GetBytes(op).CopyTo(all, 0);
            BitConverter.GetBytes(body.Length).CopyTo(all, 4);
            body.CopyTo(all, 8);
            return all;
        }

        /// One frame sent; the pipe is closed if it cannot be written within WaitMs.
        public static void Write(Stream s, int op, string json)
        {
            byte[] all = Frame(op, json);
            IAsyncResult r = s.BeginWrite(all, 0, all.Length, null, null);
            if (!r.AsyncWaitHandle.WaitOne(WaitMs)) { Close(s); throw new TimeoutException("no room in the pipe"); }
            s.EndWrite(r);
        }

        /// The next frame that is not a ping (a ping is answered with its pong: opcodes 3 and 4).
        public static string[] Next(Stream s)
        {
            for (int n = 0; n < 16; n++)
            {
                string[] f = Read(s);
                if (f[0] != "3") return f;
                Write(s, 4, f[1]);
            }
            throw new IOException("only pings");
        }

        /// One frame read ({opcode, JSON}); the pipe is closed when nothing comes within WaitMs.
        public static string[] Read(Stream s)
        {
            byte[] head = Exactly(s, 8);
            int op = BitConverter.ToInt32(head, 0), len = BitConverter.ToInt32(head, 4);
            if (len < 0 || len > (1 << 20)) throw new IOException("frame of " + len.ToString(CultureInfo.InvariantCulture) + " bytes");
            return new string[] { op.ToString(CultureInfo.InvariantCulture), Encoding.UTF8.GetString(Exactly(s, len)) };
        }

        static byte[] Exactly(Stream s, int n)
        {
            byte[] b = new byte[n];
            int got = 0;
            while (got < n)
            {
                // (an asynchronous read: closing the pipe ends it; a waiting synchronous read would go on waiting)
                IAsyncResult r = s.BeginRead(b, got, n - got, null, null);
                if (!r.AsyncWaitHandle.WaitOne(WaitMs)) { Close(s); throw new TimeoutException("no answer"); }
                int k = s.EndRead(r);
                if (k <= 0) throw new EndOfStreamException();
                got += k;
            }
            return b;
        }

        static void Close(Stream s)
        {
            try { s.Dispose(); } catch (Exception) { }
        }

        static string Short(string json)
        {
            string t = (json ?? "").Replace('\r', ' ').Replace('\n', ' ');
            return t.Length > 160 ? t.Substring(0, 160) + "…" : t;
        }
    }
}
