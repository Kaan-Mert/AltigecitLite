// Windows süreç bilgileri: süreç listesi, dosya yolu, açılış zamanı, yönetici mi, ortam değişkenleri, bir bağlantının sahibi.
// Yalnızca okur. Bitir dışında hiçbir sürece dokunmaz; Bitir'i yalnızca Discord.cs, doğruladığı Discord süreçleri için çağırır.

using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class Surec
{
    public const uint Sonlandir = 0x1, BellekOku = 0x10, SinirliSorgu = 0x1000, Senkron = 0x100000;

    public readonly record struct Ozet(int Pid, int Ust, string Ad);

    // Bütün süreçler: PID, üst süreç ve dosya adı. Sürece erişim izni gerekmez.
    public static List<Ozet> Hepsi()
    {
        var liste = new List<Ozet>();
        nint anlik = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        if (anlik == -1) return liste;
        try
        {
            var g = new SurecGirdisi { Boy = (uint)Marshal.SizeOf<SurecGirdisi>() };
            for (bool var = Process32FirstW(anlik, ref g); var; var = Process32NextW(anlik, ref g))
                liste.Add(new((int)g.Pid, (int)g.UstPid, g.Ad));
        }
        finally { CloseHandle(anlik); }
        return liste;
    }

    public static int? Oturum(int pid) => ProcessIdToSessionId((uint)pid, out uint o) ? (int)o : null;

    public static SafeProcessHandle? Ac(int pid, uint erisim) => Ac(pid, erisim, out _);

    // yok: süreç bu arada kapanmış (ERROR_INVALID_PARAMETER). Erişimin reddedilmesinden ayrıdır.
    public static SafeProcessHandle? Ac(int pid, uint erisim, out bool yok)
    {
        nint h = OpenProcess(erisim, false, pid);
        yok = h == 0 && Marshal.GetLastPInvokeError() == 87;
        return h == 0 ? null : new SafeProcessHandle(h, ownsHandle: true);
    }

    public static string? Yol(SafeProcessHandle h)
    {
        var b = new char[1024];
        int n = b.Length;
        return QueryFullProcessImageNameW(h, 0, b, ref n) ? new string(b, 0, n) : null;
    }

    public static DateTime? Baslama(SafeProcessHandle h) =>
        GetProcessTimes(h, out long acilis, out _, out _, out _) ? DateTime.FromFileTime(acilis) : null;

    // true: yönetici olarak (yükseltilmiş) çalışıyor. null: Windows söylemedi.
    public static (SecurityIdentifier? Kullanici, bool? Yonetici) Kimlik(SafeProcessHandle h)
    {
        if (!OpenProcessToken(h, 8, out nint jeton)) return (null, null); // TOKEN_QUERY
        nint tampon = Marshal.AllocHGlobal(256);
        try
        {
            SecurityIdentifier? kullanici = GetTokenInformation(jeton, 1, tampon, 256, out _) // TokenUser
                ? new SecurityIdentifier(Marshal.ReadIntPtr(tampon)) : null;
            bool? yonetici = GetTokenInformation(jeton, 20, tampon, 4, out _) ? Marshal.ReadInt32(tampon) != 0 : null; // TokenElevation
#if LITE_DISCORD_TEST
            // Sadece DiscordTest derlemesinde ve yalnızca testin oluşturduğu sahte süreçlerde.
            yonetici = Test.SahteYetki(h, yonetici);
#endif
            return (kullanici, yonetici);
        }
        finally
        {
            Marshal.FreeHGlobal(tampon);
            CloseHandle(jeton);
        }
    }

    // Kapanmış ama tutamağı açık kaldığı için listede görünen süreçler false. Bilinmiyorsa true.
    public static bool Calisiyor(SafeProcessHandle h) => !GetExitCodeProcess(h, out uint kod) || kod == 259; // STILL_ACTIVE

    public static bool Bitir(SafeProcessHandle h) => TerminateProcess(h, 1);

    public static bool Bekle(SafeProcessHandle h, int ms) => WaitForSingleObject(h, (uint)Math.Max(0, ms)) == 0;

    public sealed record Bellek(string? KomutSatiri, Dictionary<string, string>? Ortam);

    // Sürecin şu anki komut satırı ve istenen ortam değişkenleri (PEB'den). Tutamak SinirliSorgu | BellekOku ile açılmış olmalı.
    // Süreç kendi değişkenini sildiyse burada da silinmiş görünür; Discord'un güncelleyicisinin gördüğü budur.
    // En az veri: degiskenler null ise ortam hiç okunmaz; verilirse yalnızca onlar tutulur, gerisi hemen atılır.
    // Yalnızca 64 bit süreçler; okunamazsa null.
    public static Bellek? Oku(SafeProcessHandle h, IReadOnlyCollection<string>? degiskenler)
    {
        if (!Environment.Is64BitProcess || !IsWow64Process(h, out bool wow) || wow) return null;
        var temel = new TemelBilgi();
        if (NtQueryInformationProcess(h, 0, ref temel, Marshal.SizeOf<TemelBilgi>(), out _) != 0) return null;
        nint parametreler = Isaretci(h, temel.Peb + 0x20); // PEB.ProcessParameters
        if (parametreler == 0) return null;

        string? komut = null;
        if (Parca(h, parametreler + 0x70, 16) is byte[] us) // RTL_USER_PROCESS_PARAMETERS.CommandLine
        {
            int boy = BitConverter.ToUInt16(us, 0);
            nint yer = (nint)BitConverter.ToInt64(us, 8);
            if (boy > 0 && boy <= 65534 && yer != 0 && Parca(h, yer, boy) is byte[] k) komut = Encoding.Unicode.GetString(k);
        }

        Dictionary<string, string>? ortam = null;
        if (degiskenler != null)
        {
            nint adres = Isaretci(h, parametreler + 0x80); // .Environment
            long yapiBoyu = Parca(h, parametreler + 4, 4) is byte[] b ? BitConverter.ToUInt32(b) : 0;
            long ortamBoyu = yapiBoyu >= 0x3F8 ? Isaretci(h, parametreler + 0x3F0) : 0; // .EnvironmentSize
            if (adres != 0 && ortamBoyu is > 0 and <= 1 << 20 && Parca(h, adres, (int)ortamBoyu) is byte[] o)
                ortam = OrtamAyristir(Encoding.Unicode.GetString(o), degiskenler);
        }
        return new(komut, ortam);
    }

    // Ortam bloğundan yalnızca istenen değişkenleri alır.
    public static Dictionary<string, string> OrtamAyristir(string blok, IReadOnlyCollection<string> istenen)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string g in blok.Split('\0'))
        {
            if (g.Length == 0) break; // iki \0: blok bitti
            int esit = g.IndexOf('=', 1); // "=C:=C:\..." gibi gizli girdiler '=' ile başlar
            if (g[0] == '=' || esit <= 0) continue;
            string ad = g[..esit];
            if (istenen.Contains(ad, StringComparer.OrdinalIgnoreCase)) d.TryAdd(ad, g[(esit + 1)..]);
        }
        return d;
    }

    static nint Isaretci(SafeProcessHandle h, nint adres) => Parca(h, adres, 8) is byte[] b ? (nint)BitConverter.ToInt64(b) : 0;

    static byte[]? Parca(SafeProcessHandle h, nint adres, int boy)
    {
        var b = new byte[boy];
        return ReadProcessMemory(h, adres, b, boy, out nint okunan) && okunan == boy ? b : null;
    }

    // Bu süreçlerden birinin açık UDP soketi var mı (IPv4 ya da IPv6)? Discord'un sesi UDP ile gider. Okunamazsa null.
    public static bool? UdpVar(IReadOnlySet<int> pidler)
    {
        foreach (var (aile, satir, pidYeri) in new[] { (2, 12, 8), (23, 28, 24) }) // AF_INET, AF_INET6: MIB_UDP(6)ROW_OWNER_PID
        {
            int boy = 0;
            GetExtendedUdpTable(0, ref boy, false, aile, 1, 0); // UDP_TABLE_OWNER_PID
            bool okundu = false;
            for (int deneme = 0; deneme < 3 && !okundu; deneme++)
            {
                boy += 4096;
                nint tablo = Marshal.AllocHGlobal(boy);
                try
                {
                    uint sonuc = GetExtendedUdpTable(tablo, ref boy, false, aile, 1, 0);
                    if (sonuc == 122) continue; // ERROR_INSUFFICIENT_BUFFER
                    if (sonuc != 0) return null;
                    int adet = Marshal.ReadInt32(tablo);
                    for (int i = 0; i < adet; i++)
                        if (pidler.Contains(Marshal.ReadInt32(tablo + 4 + i * satir, pidYeri))) return true;
                    okundu = true;
                }
                finally { Marshal.FreeHGlobal(tablo); }
            }
            if (!okundu) return null;
        }
        return false;
    }

    // Bir TCP bağlantısının öbür ucundaki sürecin PID'i. istemci: bağlanan tarafın adresi, dinlenen: bizim adresimiz ve portumuz.
    // İki adres, iki port ve bağlantının kurulu olması (ESTABLISHED) birlikte doğrulanır.
    public static int? BaglantiSahibi(IPEndPoint istemci, IPEndPoint dinlenen)
    {
        static IPAddress V4(IPAddress a) => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;
        IPAddress ip = V4(istemci.Address), biz = V4(dinlenen.Address);
        if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || biz.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return null;
        uint adres = BitConverter.ToUInt32(ip.GetAddressBytes()), bizimAdres = BitConverter.ToUInt32(biz.GetAddressBytes());
        int port = dinlenen.Port;
        int boy = 0;
        GetExtendedTcpTable(0, ref boy, false, 2, 4, 0); // AF_INET, TCP_TABLE_OWNER_PID_CONNECTIONS
        for (int deneme = 0; deneme < 3; deneme++)
        {
            boy += 4096; // bu arada yeni bağlantılar açılmış olabilir
            nint tablo = Marshal.AllocHGlobal(boy);
            try
            {
                uint sonuc = GetExtendedTcpTable(tablo, ref boy, false, 2, 4, 0);
                if (sonuc == 122) continue; // ERROR_INSUFFICIENT_BUFFER
                if (sonuc != 0) return null;
                int adet = Marshal.ReadInt32(tablo);
                for (int i = 0; i < adet; i++)
                {
                    nint s = tablo + 4 + i * 24; // MIB_TCPROW_OWNER_PID: durum, yerel adres, yerel port, uzak adres, uzak port, PID
                    if (Marshal.ReadInt32(s) == 5 // MIB_TCP_STATE_ESTAB
                        && (uint)Marshal.ReadInt32(s, 4) == adres && Port(Marshal.ReadInt32(s, 8)) == istemci.Port
                        && (uint)Marshal.ReadInt32(s, 12) == bizimAdres && Port(Marshal.ReadInt32(s, 16)) == port)
                        return Marshal.ReadInt32(s, 20);
                }
                return null;
            }
            finally { Marshal.FreeHGlobal(tablo); }
        }
        return null;
    }

    static int Port(int p) => ((p & 0xFF) << 8) | ((p >> 8) & 0xFF); // ağ bayt sırasından

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SurecGirdisi
    {
        public uint Boy, Kullanim, Pid;
        public nint Yigin;
        public uint Modul, IsParcacigi, UstPid;
        public int Oncelik;
        public uint Bayrak;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Ad;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TemelBilgi { public nint Cikis, Peb, Yakinlik, Oncelik, Pid, UstPid; }

    [DllImport("kernel32.dll", SetLastError = true)] static extern nint CreateToolhelp32Snapshot(uint bayrak, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint anlik, ref SurecGirdisi g);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint anlik, ref SurecGirdisi g);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid, out uint oturum);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint OpenProcess(uint erisim, bool miras, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(SafeProcessHandle h, uint bayrak, char[] ad, ref int boy);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle h, out long acilis, out long cikis, out long cekirdek, out long kullanici);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(SafeProcessHandle h, uint erisim, out nint jeton);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(nint jeton, int tur, nint tampon, int boy, out int donen);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(SafeProcessHandle h, uint kod);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeProcessHandle h, out uint kod);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(SafeProcessHandle h, uint ms);
    [DllImport("kernel32.dll")] static extern bool IsWow64Process(SafeProcessHandle h, out bool wow);
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(SafeProcessHandle h, int tur, ref TemelBilgi bilgi, int boy, out int donen);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(SafeProcessHandle h, nint adres, byte[] tampon, nint boy, out nint okunan);
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(nint tablo, ref int boy, bool sirala, int aile, int tur, uint ayrilmis);
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(nint tablo, ref int boy, bool sirala, int aile, int tur, uint ayrilmis);
}
