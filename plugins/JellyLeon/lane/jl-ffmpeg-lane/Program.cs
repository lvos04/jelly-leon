// B03-063, ADR-0049: de lanewrapper jl-ffmpeg-lane (NativeAOT, execv zonder shell).
// Herschrijft uitsluitend het nodepad (/dev/dri/renderD<n>) in "-init_hw_device vaapi=<alias>:<node>", "drm=<alias>:<node>"
// en "-hwaccel_device <node>"; alle andere argumenten blijven byte-gelijk. Elke fout of time-out = ongewijzigd doorgeven.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace JellyLeon.Lane;

/// <summary>Ingang: lees de ruwe argumenten, vraag zo nodig de node en voer ffmpeg uit met execv.</summary>
internal static class Program
{
    internal const string StandaardFfmpeg = "/usr/lib/jellyfin-ffmpeg/ffmpeg";
    internal const string StandaardSocket = "/run/jelly-leon/lane.sock";
    internal const int TimeoutMs = 150;

    public static int Main(string[] ruw)
    {
        string doel = StandaardFfmpeg;
        byte[][]? origineel = null;
        byte[][]? args = null;
        try
        {
            // Ruwe bytes uit /proc/self/cmdline: string[] args zou ongeldige UTF-8 in paden vervangen (niet byte-gelijk).
            origineel = Argumenten.Lees(File.ReadAllBytes("/proc/self/cmdline"))[1..];
            args = origineel;
            // Vaste paden, geen omgevingsvariabele. Alleen de JIT-testbouw leest ze uit zijn runtimeconfig.json (AppContext);
            // NativeAOT leest dat bestand niet en kent hier alleen de bij de bouw vastgelegde waarden (geen).
            doel = AppContext.GetData("JellyLeon.Lane.Ffmpeg") as string ?? StandaardFfmpeg;
            string socket = AppContext.GetData("JellyLeon.Lane.Socket") as string ?? StandaardSocket;
            if (Argumenten.Herschrijfbaar(args, out string? standaardNode))
            {
                string? node = Socketvraag.VraagNode(socket, args, standaardNode!, TimeoutMs, Exec.EigenUid());
                if (node is not null)
                {
                    args = Argumenten.Herschrijf(args, Encoding.ASCII.GetBytes(node));
                }
            }
        }
#pragma warning disable CA1031 // Review S-G4-02 (R-VEILIG): elke fout vóór execv = ffmpeg met de ongewijzigde regel.
        catch (Exception)
#pragma warning restore CA1031
        {
            args = origineel;
        }

        // Terugval: de ruwe argumenten van de runtime (alleen als /proc/self/cmdline niet te lezen of te ontleden was).
        return Exec.Voer(doel, args ?? [.. ruw.Select(a => Encoding.UTF8.GetBytes(a))]);
    }
}

/// <summary>Zuivere argumentlogica (bytes in, bytes uit).</summary>
internal static class Argumenten
{
    private static readonly byte[] InitHwDevice = "-init_hw_device"u8.ToArray();
    private static readonly byte[] HwaccelDevice = "-hwaccel_device"u8.ToArray();
    private static readonly byte[] Invoer = "-i"u8.ToArray();

    public static byte[][] Lees(byte[] cmdline)
    {
        var uit = new List<byte[]>();
        int begin = 0;
        for (int i = 0; i < cmdline.Length; i++)
        {
            if (cmdline[i] == 0)
            {
                uit.Add(cmdline[begin..i]);
                begin = i + 1;
            }
        }

        return uit.ToArray();
    }

    /// <summary>Een job (met "-i") met minstens één nodepad. Probes zonder invoer gaan zonder socket door.</summary>
    public static bool Herschrijfbaar(byte[][] args, out string? standaardNode)
    {
        standaardNode = null;
        bool invoer = false;
        foreach (var (_, begin, lengte, waarde) in Nodes(args))
        {
            standaardNode ??= Encoding.ASCII.GetString(waarde, begin, lengte);
        }

        for (int i = 0; i < args.Length - 1 && !invoer; i++)
        {
            invoer = args[i].AsSpan().SequenceEqual(Invoer);
        }

        return invoer && standaardNode is not null;
    }

    public static byte[][] Herschrijf(byte[][] args, byte[] node)
    {
        var uit = (byte[][])args.Clone();
        foreach (var (index, begin, lengte, waarde) in Nodes(args))
        {
            uit[index] = [.. waarde.AsSpan(0, begin), .. node, .. waarde.AsSpan(begin + lengte)];
        }

        return uit;
    }

    /// <summary>
    /// De needs van BOUWPLAN F5.5.3 uit de regel die de server bouwde: videoencoder (<c>-codec:v:0</c>), tonemapping en
    /// doelhoogte uit de filters. Hoogte 0 = niet in de regel (geen schaalfilter); dan telt de zwaardere 2160-klasse.
    /// Tonemapping weegt zwaarder dan de encoder; zonder hardware-encoder blijft alleen decode over.
    /// </summary>
    public static (bool Av1, bool Hevc, string Tonemap, int Hoogte, string Werkklasse) Behoefte(byte[][] args)
    {
        string encoder = string.Empty;
        var filters = new StringBuilder();
        for (int i = 0; i < args.Length - 1; i++)
        {
            string vlag = Encoding.UTF8.GetString(args[i]);
            if (vlag is "-codec:v:0" or "-codec:v" or "-c:v" or "-c:v:0" or "-vcodec")
            {
                encoder = Encoding.UTF8.GetString(args[++i]);
            }
            else if (vlag is "-vf" or "-filter:v" or "-filter:v:0" or "-filter_complex")
            {
                filters.Append(Encoding.UTF8.GetString(args[++i])).Append(',');
            }
        }

        string f = filters.ToString();
        bool av1 = encoder.StartsWith("av1_", StringComparison.Ordinal);
        bool hevc = encoder.StartsWith("hevc_", StringComparison.Ordinal);
        bool h264 = encoder.StartsWith("h264_", StringComparison.Ordinal);
        string tonemap = f.Contains("tonemap_opencl", StringComparison.Ordinal) ? "opencl"
            : f.Contains("tonemap_vaapi", StringComparison.Ordinal) || (f.Contains("vpp_qsv", StringComparison.Ordinal) && f.Contains("tonemap=1", StringComparison.Ordinal)) ? "vpp"
            : "none";
        int hoogte = Hoogte(f);
        string res = hoogte is > 0 and <= 1440 ? "1080" : "2160";
        string klasse = tonemap switch
        {
            "vpp" => "tm_vpp_",
            "opencl" => "tm_ocl_",
            _ => av1 ? "enc_av1_" : hevc ? "enc_hevc_" : h264 ? "enc_h264_" : "decode_",
        };
        return (av1, hevc, tonemap, hoogte, klasse + res);
    }

    /// <summary>De grootste <c>h=&lt;getal&gt;</c> na <c>:</c>, <c>=</c> of <c>,</c> in de filters (scale_vaapi, vpp_qsv, scale_qsv); anders 0.</summary>
    private static int Hoogte(string filters)
    {
        int max = 0;
        for (int i = filters.IndexOf("h=", StringComparison.Ordinal); i >= 0; i = filters.IndexOf("h=", i + 2, StringComparison.Ordinal))
        {
            if (i == 0 || filters[i - 1] is not (':' or '=' or ','))
            {
                continue;
            }

            int j = i + 2, waarde = 0;
            while (j < filters.Length && j < i + 7 && char.IsAsciiDigit(filters[j]))
            {
                waarde = (waarde * 10) + (filters[j++] - '0');
            }

            max = Math.Max(max, waarde);
        }

        return max;
    }

    /// <summary>Elke plek met een nodepad: (index van het argument, begin, lengte, argument).</summary>
    private static IEnumerable<(int Index, int Begin, int Lengte, byte[] Waarde)> Nodes(byte[][] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            var vlag = args[i].AsSpan();
            byte[] w = args[i + 1];
            if (vlag.SequenceEqual(HwaccelDevice))
            {
                if (IsNode(w, 0, w.Length))
                {
                    yield return (i + 1, 0, w.Length, w);
                }

                i++;
            }
            else if (vlag.SequenceEqual(InitHwDevice))
            {
                var s = w.AsSpan();
                if (s.StartsWith("vaapi="u8) || s.StartsWith("drm="u8))
                {
                    int dp = s.IndexOf((byte)':');
                    int at = s.IndexOf((byte)'@');
                    if (dp > 0 && (at < 0 || at > dp))
                    {
                        int eind = s[(dp + 1)..].IndexOf((byte)',');
                        int lengte = eind < 0 ? s.Length - dp - 1 : eind;
                        if (IsNode(w, dp + 1, lengte))
                        {
                            yield return (i + 1, dp + 1, lengte, w);
                        }
                    }
                }

                i++;
            }
        }
    }

    /// <summary>Alleen een rendernode (/dev/dri/renderD plus 1 tot 4 cijfers) is een nodepad; card0 en andere paden niet.</summary>
    private static bool IsNode(byte[] w, int begin, int lengte) => IsRendernode(w.AsSpan(begin, lengte));

    /// <summary>Alleen een rendernode komt terug in de regel; elk ander antwoord betekent ongewijzigd doorgeven.</summary>
    public static bool GeldigAntwoord(string node) => IsRendernode(Encoding.UTF8.GetBytes(node));

    private static bool IsRendernode(ReadOnlySpan<byte> pad)
    {
        ReadOnlySpan<byte> voorvoegsel = "/dev/dri/renderD"u8;
        if (!pad.StartsWith(voorvoegsel) || pad.Length == voorvoegsel.Length || pad.Length > voorvoegsel.Length + 4)
        {
            return false;
        }

        foreach (byte b in pad[voorvoegsel.Length..])
        {
            if (b is < (byte)'0' or > (byte)'9')
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Eén JSON-regel heen, één terug, binnen de time-out; elke fout geeft null.</summary>
internal static class Socketvraag
{
    private const int SolSocket = 1;
    private const int SoPeercred = 17;

    /// <summary>
    /// Vraagt de node; alleen een antwoord van een socket van <paramref name="eigenUid"/> (SO_PEERCRED: de gebruiker van de
    /// server, die ook de wrapper start) telt. Elke uitzondering, ook een onverwachte, geeft null: ffmpeg start altijd.
    /// </summary>
    public static string? VraagNode(string pad, byte[][] args, string standaardNode, int timeoutMs, uint eigenUid)
    {
        long einde = Environment.TickCount64 + timeoutMs;
        try
        {
            using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Blocking = false;
            try
            {
                s.Connect(new UnixDomainSocketEndPoint(pad));
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock or SocketError.InProgress)
            {
                if (!s.Poll(Rest(einde) * 1000, SelectMode.SelectWrite) || !s.Connected)
                {
                    return null;
                }
            }

            if (PeerUid(s) != eigenUid)
            {
                return null;
            }

            s.Blocking = true;
            // SendTimeout 0 betekent oneindig: zonder resttijd niet meer versturen (review S-G4-02).
            if (Rest(einde) <= 0)
            {
                return null;
            }

            s.SendTimeout = Math.Max(1, Rest(einde));
            s.Send(Verzoek(args, standaardNode));
            var buffer = new byte[4096];
            int gelezen = 0;
            while (gelezen < buffer.Length)
            {
                int rest = Rest(einde);
                if (rest <= 0)
                {
                    return null;
                }

                s.ReceiveTimeout = rest;
                int n = s.Receive(buffer, gelezen, buffer.Length - gelezen, SocketFlags.None);
                if (n == 0)
                {
                    break;
                }

                gelezen += n;
                if (Array.IndexOf(buffer, (byte)'\n', 0, gelezen) >= 0)
                {
                    break;
                }
            }

            int nl = Array.IndexOf(buffer, (byte)'\n', 0, gelezen);
            return Lees(buffer.AsSpan(0, nl < 0 ? gelezen : nl));
        }
#pragma warning disable CA1031 // Bewust alles vangen: elke fout in de socketvraag betekent ongewijzigd doorgeven (ADR-0049 §4).
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>De uid van de andere kant volgens de kernel (struct ucred: pid, uid, gid); null als de kernel niets geeft.</summary>
    private static uint? PeerUid(Socket s)
    {
        var ucred = new byte[12];
        return s.GetRawSocketOption(SolSocket, SoPeercred, ucred) == ucred.Length ? BitConverter.ToUInt32(ucred, 4) : null;
    }

    private static int Rest(long einde) => (int)Math.Max(0, einde - Environment.TickCount64);

    internal static byte[] Verzoek(byte[][] args, string standaardNode, int? procesId = null)
    {
        string uitvoerPad = Encoding.UTF8.GetString(args[^1]);
        var (jobKey, kind) = SleutelEnSoort(uitvoerPad, procesId ?? Environment.ProcessId);
        var (av1, hevc, tonemap, hoogte, werkklasse) = Argumenten.Behoefte(args);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var a in args)
        {
            hash.AppendData(a);
            hash.AppendData([0]);
        }

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 2);
            w.WriteString("job_key", jobKey);
            w.WriteString("kind", kind);
            w.WriteString("default_node", standaardNode);
            w.WriteStartObject("needs");
            w.WriteBoolean("av1_encode", av1);
            w.WriteBoolean("hevc_encode", hevc);
            w.WriteString("tonemap", tonemap);
            w.WriteNumber("height", hoogte);
            w.WriteString("work_class", werkklasse);
            w.WriteEndObject();
            w.WriteString("argv_digest", Convert.ToHexStringLower(hash.GetHashAndReset()));
            w.WriteEndObject();
        }

        ms.WriteByte((byte)'\n');
        return ms.ToArray();
    }

    /// <summary>
    /// Live-sessies houden alleen de bestandsstam als sleutel (spoelen en hervatten). Beeldreeksen/batch-jobs
    /// (zoals trickplay <c>&lt;guid&gt;/%08d.jpg</c>) krijgen oudermap en proces-ID mee zodat parallelle jobs niet delen.
    /// </summary>
    internal static (string JobKey, string Kind) SleutelEnSoort(string uitvoerPad, int procesId)
    {
        int slash = uitvoerPad.LastIndexOf('/');
        string naam = slash >= 0 ? uitvoerPad[(slash + 1)..] : uitvoerPad;
        int punt = naam.LastIndexOf('.');
        string stam = punt > 0 ? naam[..punt] : naam;
        string extensie = punt > 0 ? naam[(punt + 1)..] : string.Empty;
        string kind = Soort(naam, extensie);
        if (kind != "batch")
        {
            return (stam, kind);
        }

        string ouder = string.Empty;
        if (slash > 0)
        {
            string map = uitvoerPad[..slash].TrimEnd('/');
            int ouderSlash = map.LastIndexOf('/');
            ouder = ouderSlash >= 0 ? map[(ouderSlash + 1)..] : map;
        }

        string basis = string.IsNullOrEmpty(ouder) ? stam : $"{ouder}/{stam}";
        string achtervoegsel = "#" + procesId.ToString(CultureInfo.InvariantCulture);
        const int maxLengte = 256;
        if (basis.Length + achtervoegsel.Length > maxLengte)
        {
            int ruimte = Math.Max(0, maxLengte - achtervoegsel.Length);
            basis = basis[^ruimte..];
        }

        return (basis + achtervoegsel, kind);
    }

    /// <summary>
    /// BOUWPLAN F5.5.3: HLS- en progressieve uitvoer = live; beeldreeksen (trickplay, keyframe- en extractiepatronen met
    /// <c>%</c> of een beeldextensie) = batch; de rest other. Patronen staan in de golden file.
    /// </summary>
    internal static string Soort(string naam, string extensie) =>
        naam.Contains('%', StringComparison.Ordinal) || extensie.ToLowerInvariant() is "jpg" or "jpeg" or "png" or "webp" or "bif" ? "batch"
        : extensie.ToLowerInvariant() is "m3u8" or "mkv" or "mp4" or "m4v" or "ts" or "webm" or "mov" or "ogv" ? "live"
        : "other";

    internal static string? Lees(ReadOnlySpan<byte> regel)
    {
        var reader = new Utf8JsonReader(regel);
        using var doc = JsonDocument.ParseValue(ref reader);
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int versie) || versie != 2
            || !doc.RootElement.TryGetProperty("node", out var node) || node.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string waarde = node.GetString()!;
        return Argumenten.GeldigAntwoord(waarde) ? waarde : null;
    }
}

/// <summary>execv zonder shell: hetzelfde PID, zodat upstream met "q" en Kill() de echte ffmpeg bereikt.</summary>
internal static unsafe class Exec
{
    private const int SigSetmask = 2;
    private const int SigPipe = 13;

    /// <summary>De effectieve uid van dit proces (de gebruiker van de server).</summary>
    public static uint EigenUid() => geteuid();

    public static int Voer(string doel, byte[][] args)
    {
        byte[] pad = [.. Encoding.UTF8.GetBytes(doel), 0];
        var houders = new List<GCHandle>();
        var argv = new IntPtr[args.Length + 2];
        try
        {
            argv[0] = Vast([.. pad], houders);
            for (int i = 0; i < args.Length; i++)
            {
                argv[i + 1] = Vast([.. args[i], 0], houders);
            }

            // De runtime negeert SIGPIPE en dat erft over execv; ffmpeg moet de stand van een rechtstreekse start krijgen.
            _ = signal(SigPipe, IntPtr.Zero);
            byte* leeg = stackalloc byte[128];
            new Span<byte>(leeg, 128).Clear();
            _ = sigprocmask(SigSetmask, leeg, null);
            fixed (byte* p = pad)
            fixed (IntPtr* a = argv)
            {
                _ = execv(p, a);
            }

            Console.Error.WriteLine("jl-ffmpeg-lane: execv mislukt, errno " + Marshal.GetLastPInvokeError());
            return 127;
        }
        finally
        {
            foreach (var h in houders)
            {
                h.Free();
            }
        }
    }

    private static IntPtr Vast(byte[] bytes, List<GCHandle> houders)
    {
        var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        houders.Add(h);
        return h.AddrOfPinnedObject();
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int execv(byte* path, IntPtr* argv);

    [DllImport("libc")]
    private static extern IntPtr signal(int signum, IntPtr handler);

    [DllImport("libc")]
    private static extern uint geteuid();

    [DllImport("libc")]
    private static extern int sigprocmask(int how, byte* set, byte* oldset);
}
