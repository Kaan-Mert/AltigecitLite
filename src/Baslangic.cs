// "Bilgisayar açılınca başlat" kutucuğu: Windows'un kullanıcıya ait başlangıç listesine (HKCU\...\Run) tek satır ekler ya da siler.
// Yönetici izni gerekmez. Altıgeçit Lite oradan --simge ile açılır: pencere göstermeden, saatin yanında.

using Microsoft.Win32;

static class Baslangic
{
    public const string Ad = "AltigecitLite";
    public const string Liste = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string Onay = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // Görev Yöneticisi'ndeki aç/kapat
    public static string Komut(string exe) => $"\"{exe}\" --simge";
    public static bool Bizim(KayitDegeri? kayit, string exe) => Komut(exe).Equals(kayit?.Deger as string, StringComparison.OrdinalIgnoreCase); // yol, harf büyüklüğüne bakmaz

    // Testler sahte defter verir.
    public static IKayitDefteri Defter = GercekKayitDefteri.Ornek;

    // "Altigecit", Lite'tan önceki ayrı uygulamanın girdisi: yalnızca okunur. Eksik yerel dosya ile erişim hatasını ayır.
    public static bool KlasikKaydiVar(IKayitDefteri? d = null)
    {
        const string ad = "Altigecit";
        d ??= Defter;
        try
        {
            if (d.Oku(Liste, ad) is not { } kayit || DevreDisi(d, ad)) return false;
            if (kayit.Deger is not string komut) return true;
            komut = komut.Trim();
            if (kayit.Tur == RegistryValueKind.ExpandString) komut = Environment.ExpandEnvironmentVariables(komut);
            if (komut.Length == 0) return false;
            int son = komut.StartsWith('"') ? komut.IndexOf('"', 1) : komut.IndexOf(' ');
            string exe = komut.StartsWith('"') ? son > 1 ? komut[1..son] : "" : son < 0 ? komut : komut[..son];
            // Belirsiz komutları yürütme, uzak yollara erişme. Yalnızca tanınan yerel EXE'yi doğrula.
            if (!Path.IsPathFullyQualified(exe) || exe.StartsWith(@"\\") || exe.StartsWith("//")
                || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
            return !File.GetAttributes(exe).HasFlag(FileAttributes.Directory);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or NotSupportedException) { return true; }
    }

    static bool DevreDisi(IKayitDefteri d, string ad) =>
        d.Oku(Onay, ad)?.Deger is byte[] { Length: > 0 } b && (b[0] & 1) == 1;

    public static bool AcikMi(string exe, IKayitDefteri? d = null)
    {
        d ??= Defter;
        return !DevreDisi(d, Ad) && Bizim(d.Oku(Liste, Ad), exe); // klasör taşındıysa eski yol sayılmaz
    }

    public static bool Acik
    {
        get => AcikMi(Environment.ProcessPath!);
        set => Ayarla(Environment.ProcessPath!, value);
    }

    // Kapatırken yalnızca bu EXE'nin kaydını siler; başka bir kopyanınkine dokunmaz.
    public static void Ayarla(string exe, bool acik, IKayitDefteri? d = null)
    {
        d ??= Defter;
        if (acik) d.Yaz(Liste, Ad, new(Komut(exe), RegistryValueKind.String));
        else if (Bizim(d.Oku(Liste, Ad), exe)) d.Sil(Liste, Ad);
        else return;
        d.Sil(Onay, Ad);
    }
}
