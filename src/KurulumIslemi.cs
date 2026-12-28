// Kurulum ve kaldırmanın çekirdeği. Pencereleri Kurulum.cs gösterir, işi bu dosya yapar.
// Testler geçici klasör, bellekte sahte kayıt defteri, sahte kısayol, ayrı kilit adları ve adımlara yapay hata verir; gerçek
// kurulum klasörüne, kayıt defterine ve Altıgeçit Lite'ın kilitlerine dokunmazlar.
//
// Kurulum: işe başlamadan önceki durum saklanır (EXE, site listesi, kısayollar, Uygulamalar kaydının bütün değerleri, başlangıç
// kaydı ve onayı). Bir adım bozulursa bu denemede değişen her şey öncesine döner ve dönüş okunarak doğrulanır. Doğrulanamayan dönüş
// başarı sayılmaz; önceki EXE'nin yedeği o zaman silinmez.
// Kaldırma: asıl kaldırıcı ayarları temizler; program dosyalarını ve Uygulamalar kaydını geçici klasördeki yardımcı siler. Kayıt,
// EXE silinmeden silinmez: bir dosya kullanımdaysa Ayarlar > Uygulamalar'dan tekrar denenebilir.

using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;

sealed class KurulumOrtami
{
    public required string Klasor { get; init; }
    public required string[] Kisayollar { get; init; }
    public required Action<string, string> KisayolYap { get; init; } // (kısayol, hedef EXE)
    public required Func<string, string?> KisayolHedefi { get; init; }
    public IKayitDefteri Defter { get; init; } = GercekKayitDefteri.Ornek;
    public string UygulamaKilidi { get; init; } = @"Local\Altigecit";
    public string KurulumKilidi { get; init; } = @"Local\AltigecitLite-kurulum";
    public string GeciciKok { get; init; } = Path.GetTempPath(); // kaldırma yardımcısının klasörü bunun hemen altında
    public Action<string> Adim { get; init; } = _ => { }; // testler adım adına göre yapay hata fırlatır

    public string Exe => Path.Combine(Klasor, GuvenliDosya.ExeAdi);
    public string Liste => Path.Combine(Klasor, "siteler-lite.txt");
}

static class KurulumIslemi
{
    public const string KaldirmaKaydi = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AltigecitLite";

    public static bool Beklenen(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException
        or System.Runtime.InteropServices.COMException;

    static byte[]? Oku(string yol)
    {
        try { return File.ReadAllBytes(yol); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }
    static byte[]? Ozet(string yol) => Oku(yol) is byte[] b ? SHA256.HashData(b) : null;
    static bool Ayni(byte[]? a, byte[]? b) => a == null || b == null ? a == b : a.AsSpan().SequenceEqual(b);
    // Aynı EXE tekrar kurulduğunda bile bekleyen eski yardımcı yeni kurulumu silemez.
    const string KimlikAdi = "InstallId";
    public static string KurulumOzeti(KurulumOrtami o)
    {
        string kimlik = o.Defter.Oku(KaldirmaKaydi, KimlikAdi)?.Deger as string ?? "";
        byte[]? exe = Ozet(o.Exe);
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(kimlik + ":" +
            (exe == null ? "-" : Convert.ToHexString(exe)))));
    }
    static string KisayolAdi(string k) => string.Format(Dil.Sec("kısayol ({0})", "shortcut ({0})"), Path.GetFileName(Path.GetDirectoryName(k)));

    // ---------------------------------------------------------------- Kurulum

    public sealed class Onceki
    {
        public required bool ExeVardi;
        public required List<string> YokKlasorler; // kurulum klasörü ve olmayan üst klasörleri, en derinden başlayarak
        public byte[]? ExeOzeti, Liste;
        public required Dictionary<string, byte[]?> Kisayollar;
        public Dictionary<string, KayitDegeri>? Kaldirma; // null: anahtar yoktu
        public KayitDegeri? Run, Onay;
        public byte[]? YeniExeOzeti;
        public readonly Dictionary<string, byte[]> YazilanDosyalar = [];
        public readonly Dictionary<(string Anahtar, string Ad), (KayitDegeri? Eski, KayitDegeri? Yeni)> YazilanKayitlar = [];
    }

    public static Onceki Sakla(KurulumOrtami o)
    {
        Dictionary<string, KayitDegeri>? kaldirma = null;
        if (o.Defter.Adlar(KaldirmaKaydi) is string[] adlar)
        {
            kaldirma = new(StringComparer.OrdinalIgnoreCase);
            foreach (string a in adlar)
                if (o.Defter.Oku(KaldirmaKaydi, a) is KayitDegeri d) kaldirma[a] = d;
        }
        var yok = new List<string>();
        for (string? d = Path.GetFullPath(o.Klasor); d != null && !Directory.Exists(d); d = Path.GetDirectoryName(d)) yok.Add(d);
        var exeOzeti = Ozet(o.Exe);
        return new()
        {
            YokKlasorler = yok, ExeVardi = exeOzeti != null, ExeOzeti = exeOzeti, Liste = Oku(o.Liste),
            Kisayollar = o.Kisayollar.ToDictionary(k => k, Oku), Kaldirma = kaldirma,
            Run = o.Defter.Oku(Baslangic.Liste, Baslangic.Ad), Onay = o.Defter.Oku(Baslangic.Onay, Baslangic.Ad),
        };
    }

    public static List<(string Ad, KayitDegeri Deger)> KaldirmaDegerleri(KurulumOrtami o, string surum, long boyut) =>
    [
        ("DisplayName", new("Altıgeçit Lite", RegistryValueKind.String)),
        ("DisplayVersion", new(surum, RegistryValueKind.String)),
        ("Publisher", new("Altıgeçit Lite", RegistryValueKind.String)),
        ("DisplayIcon", new(o.Exe, RegistryValueKind.String)),
        ("InstallLocation", new(o.Klasor, RegistryValueKind.String)),
        ("UninstallString", new($"\"{o.Exe}\" --kaldir", RegistryValueKind.String)),
        ("EstimatedSize", new((int)(boyut / 1024), RegistryValueKind.DWord)),
        ("NoModify", new(1, RegistryValueKind.DWord)),
        ("NoRepair", new(1, RegistryValueKind.DWord)),
    ];

    public enum KurulumDurumu { Kuruldu, UygulamaAcik, GeriDonuldu, GeriDonulemedi }
    public sealed record KurulumSonucu(KurulumDurumu Durum, Onceki? Onceki, string? Hata, List<string> Donulemeyen);

    // Dosyaları ve kayıtları uygulama kilidini tutarak yazar: bu arada açılan Altıgeçit Lite "zaten açık" der, dosyaya dokunmaz. Kilit
    // dönerken bırakılır. İlk kurulum dahil her farklı yan dosya için okunan içeriğe onay istenir.
    public static KurulumSonucu Kur(KurulumOrtami o, byte[] exe, string surum, bool baslat, string? listeKaynagi, Func<byte[], bool> listeDegissin)
    {
        using var kilit = GuvenliDosya.Kilit.Al(o.UygulamaKilidi);
        if (kilit == null) return new(KurulumDurumu.UygulamaAcik, null, null, []);
        Onceki onceki;
        byte[]? liste;
        try
        {
            onceki = Sakla(o);
            liste = listeKaynagi == null || string.Equals(Path.GetFullPath(listeKaynagi), Path.GetFullPath(o.Liste),
                StringComparison.OrdinalIgnoreCase) ? null : Oku(listeKaynagi);
            if (liste != null && (Ayni(liste, onceki.Liste) || !listeDegissin(liste))) liste = null;
        }
        catch (Exception e) when (Beklenen(e))
        {
            return new(KurulumDurumu.GeriDonuldu, null, string.Format(Dil.Sec("Ön kontrol tamamlanamadı. {0}", "Pre-installation checks failed. {0}"), e.Message), []);
        }
        void KaydiYaz(string anahtar, string ad, KayitDegeri? eski, KayitDegeri? yeni)
        {
            if (!KayitDegeri.Ayni(o.Defter.Oku(anahtar, ad), eski)) throw new IOException(Dil.Sec("Kurulum sırasında bir Windows ayarı değişti.", "A Windows setting changed during installation."));
            if (KayitDegeri.Ayni(eski, yeni)) return;
            if (yeni == null) o.Defter.Sil(anahtar, ad);
            else o.Defter.Yaz(anahtar, ad, yeni);
            onceki.YazilanKayitlar[(anahtar, ad)] = (eski, yeni);
        }
        try
        {
            o.Adim("klasor");
            Directory.CreateDirectory(o.Klasor);
            o.Adim("exe");
            if (!Ayni(Ozet(o.Exe), onceki.ExeOzeti)) throw new IOException(Dil.Sec("Kurulum sırasında program dosyası değişti.", "The executable changed during installation."));
            GuvenliDosya.Degistir(o.Exe, exe, onceki.ExeOzeti);
            onceki.YeniExeOzeti = SHA256.HashData(exe);
            o.Adim("liste");
            if (liste != null)
            {
                DosyaYaz(o.Liste, liste, onceki.Liste);
                onceki.YazilanDosyalar[o.Liste] = liste;
            }
            for (int i = 0; i < o.Kisayollar.Length; i++)
            {
                o.Adim($"kisayol{i + 1}");
                string k = o.Kisayollar[i];
                if (!Ayni(Oku(k), onceki.Kisayollar[k])) throw new IOException(Dil.Sec("Kurulum sırasında kısayol değişti.", "A shortcut changed during installation."));
                string taslak = k + "." + Guid.NewGuid().ToString("N") + ".lnk";
                try
                {
                    o.KisayolYap(taslak, o.Exe);
                    var icerik = File.ReadAllBytes(taslak);
                    YerineKoy(taslak, k, onceki.Kisayollar[k]);
                    onceki.YazilanDosyalar[k] = icerik;
                }
                finally { GuvenliDosya.Sil(taslak); }
            }
            o.Adim("kayit");
            var degerler = KaldirmaDegerleri(o, surum, exe.Length);
            degerler.Add((KimlikAdi, new(Guid.NewGuid().ToString("N"), RegistryValueKind.String)));
            for (int i = 0; i < degerler.Count; i++)
            {
                if (i == 3) o.Adim("kayit-ara"); // birkaç değer yazılmışken
                var (ad, deger) = degerler[i];
                KaydiYaz(KaldirmaKaydi, ad, onceki.Kaldirma?.GetValueOrDefault(ad), deger);
            }
            o.Adim("baslangic");
            if (baslat || Baslangic.Bizim(onceki.Run, o.Exe))
            {
                KaydiYaz(Baslangic.Liste, Baslangic.Ad, onceki.Run,
                    baslat ? new(Baslangic.Komut(o.Exe), RegistryValueKind.String) : null);
                KaydiYaz(Baslangic.Onay, Baslangic.Ad, onceki.Onay, null);
            }
            return new(KurulumDurumu.Kuruldu, onceki, null, []);
        }
        catch (Exception e) when (Beklenen(e))
        {
            var d = GeriAl(o, onceki);
            return new(d.Count == 0 ? KurulumDurumu.GeriDonuldu : KurulumDurumu.GeriDonulemedi, onceki, e.Message, d);
        }
    }

    // Yeni dosyayı virüs tarayıcısı kısa süre tutabilir: yeniden dene. Hedef her denemede beklenen içerikte olmalı (null: yok), beklerken
    // başka bir programın yaptığı değişikliğin üzerine yazılmaz.
    static void YerineKoy(string gecici, string yol, byte[]? beklenen) => GuvenliDosya.Tekrarla(() =>
    {
        if (!Ayni(Oku(yol), beklenen)) throw Degisti(yol);
        File.Move(gecici, yol, overwrite: beklenen != null);
    });

    static IOException Degisti(string yol) =>
        new(string.Format(Dil.Sec("Kurulum sırasında bir dosya değişti: {0}", "A file changed during installation: {0}"), Path.GetFileName(yol)));

    // Kurulumun yazdığı dosyayı siler. Her denemede yeniden bakılır: beklerken başkası değiştirdiyse dosya kalır.
    static bool BizimseSil(string yol, Func<bool> bizim)
    {
        GuvenliDosya.Tekrarla(() =>
        {
            if (!File.Exists(yol)) return;
            if (!bizim()) throw Degisti(yol);
            File.Delete(yol);
        });
        return !File.Exists(yol);
    }

    static void DosyaYaz(string yol, byte[] icerik, byte[]? beklenen)
    {
        string gecici = yol + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(gecici, icerik);
            YerineKoy(gecici, yol, beklenen);
        }
        finally { GuvenliDosya.Sil(gecici); }
    }

    // Bu denemede değişen her şeyi öncesine döndürür ve okuyarak doğrular. Dönülemeyenleri döndürür (boşsa tam döndü).
    // Önceden var olan öğeler silinmez, eski içeriğine döner; yalnızca bu denemede oluşanlar silinir.
    public static List<string> GeriAl(KurulumOrtami o, Onceki on)
    {
        var d = new List<string>();
        void Dene(string kimlik, string ad, Func<bool> is_)
        {
            try
            {
                o.Adim("geri:" + kimlik);
                if (!is_()) d.Add(ad);
            }
            catch (Exception e) when (Beklenen(e)) { d.Add($"{ad} ({e.Message})"); }
        }
        if (on.YeniExeOzeti != null) Dene("exe", Dil.Sec("program dosyası", "executable"), () =>
        {
            if (!Ayni(Ozet(o.Exe), on.YeniExeOzeti)) return false;
            if (!on.ExeVardi) return BizimseSil(o.Exe, () => Ayni(Ozet(o.Exe), on.YeniExeOzeti));
            string yedek = GuvenliDosya.Yedek(o.Exe);
            if (!Ayni(Ozet(o.Exe), on.ExeOzeti))
            {
                if (!Ayni(Ozet(yedek), on.ExeOzeti)) return false; // sağlam yedek yok: hiçbir şeye dokunma
                // Yeni yazılan EXE'yi virüs tarayıcısı kısa süre açık tutabilir: yeniden dene. Kopya önce yanına yazılıp tek adımda konur.
                string gecici = o.Exe + ".yeni";
                GuvenliDosya.Tekrarla(() => File.Copy(yedek, gecici, overwrite: true));
                try
                {
                    GuvenliDosya.Tekrarla(() =>
                    {
                        if (!Ayni(Ozet(o.Exe), on.YeniExeOzeti)) throw Degisti(o.Exe);
                        File.Move(gecici, o.Exe, overwrite: true);
                    });
                }
                finally { GuvenliDosya.Sil(gecici); }
            }
            if (!Ayni(Ozet(o.Exe), on.ExeOzeti)) return false; // yedek yerinde kalır
            GuvenliDosya.Sil(yedek);
            return true;
        });
        foreach (var (yol, yazilan) in on.YazilanDosyalar)
        {
            bool liste = yol == o.Liste;
            Dene(liste ? "liste" : "kisayol", liste ? Dil.Sec("site listesi", "site list") : KisayolAdi(yol), () =>
                Ayni(Oku(yol), yazilan) && DosyayiGeriKoy(yol, liste ? on.Liste : on.Kisayollar[yol], yazilan));
        }
        foreach (var ((anahtar, ad), (eski, yeni)) in on.YazilanKayitlar)
        {
            string etiket = anahtar == KaldirmaKaydi ? Dil.Sec("Uygulamalar kaydı", "Apps entry") : anahtar == Baslangic.Liste ? Dil.Sec("başlangıç kaydı", "startup entry") : Dil.Sec("başlangıç onayı", "startup approval");
            Dene("defter", etiket, () =>
            {
                if (!KayitDegeri.Ayni(o.Defter.Oku(anahtar, ad), yeni)) return false;
                if (eski == null) o.Defter.Sil(anahtar, ad);
                else o.Defter.Yaz(anahtar, ad, eski);
                return KayitDegeri.Ayni(o.Defter.Oku(anahtar, ad), eski);
            });
        }
        if (on.Kaldirma == null && on.YazilanKayitlar.Keys.Any(k => k.Anahtar == KaldirmaKaydi))
            Dene("uygulamalar", Dil.Sec("Uygulamalar kaydı", "Apps entry"), () =>
            {
                if (o.Defter.Adlar(KaldirmaKaydi) is not { Length: 0 }) return true;
                o.Defter.AnahtarSil(KaldirmaKaydi);
                return o.Defter.Adlar(KaldirmaKaydi) == null;
            });
        Dene("klasor", Dil.Sec("program klasörü", "program folder"), () =>
        {
            // Bu denemede oluşan klasörler (üstleri de), boşsa. İçinde başka dosya varsa bırakılır; bu bir başarısızlık değil.
            foreach (string k in on.YokKlasorler)
                if (Directory.Exists(k) && !Directory.EnumerateFileSystemEntries(k).Any()) Directory.Delete(k);
            return true;
        });
        return d;
    }

    static bool DosyayiGeriKoy(string yol, byte[]? onceki, byte[] yazilan)
    {
        if (onceki == null) return BizimseSil(yol, () => Ayni(Oku(yol), yazilan));
        if (!Ayni(yazilan, onceki)) DosyaYaz(yol, onceki, yazilan);
        return Ayni(Oku(yol), onceki);
    }


    public enum AcilisDurumu { Hazir, Baslatilamadi, ZatenAcik, Gecikti, OnayBekliyor, GeriDonuldu, Kaldirildi, GeriDonulemedi }
    // Geri dönüşten sonra önceki sürüm: hazır sinyali verdi (Acildi), çalışıyor ama sinyal vermedi (Baslatildi; sinyali bilmeyen eski
    // bir sürüm de olabilir) ya da çalışmıyor (Acilamadi).
    public enum OncekiSurum { Yok, Acildi, Baslatildi, Acilamadi }
    public sealed record AcilisSonucu(AcilisDurumu Durum, int? CikisKodu, List<string> Donulemeyen, OncekiSurum Onceki = OncekiSurum.Yok);

    // Bir sürümü bu açılışa özel adlı sinyalle açar ve hazır olmasını bekler. Hiç başlatılamazsa çökmüş sayılır.
    static (GuvenliDosya.HazirSonucu Sonuc, int? Kod) Baslat(string exe, Func<string, string[], Process?> baslat, TimeSpan sure)
    {
        var (olay, ad) = GuvenliDosya.HazirOlayi();
        using (olay)
        using (var soru = new Semaphore(0, int.MaxValue, ad + "-soru")) // sayılır: art arda açılan pencerelerin sinyalleri birleşmez
        using (var yanit = new Semaphore(0, int.MaxValue, ad + "-yanit"))
            try
            {
                using var p = baslat(exe, ["--hazir", ad]);
                if (p == null) return (GuvenliDosya.HazirSonucu.Coktu, null);
                var s = GuvenliDosya.HazirBekle(p, olay, sure, soru, yanit);
                return (s, p.HasExited ? p.ExitCode : null);
            }
            catch (Win32Exception) { return (GuvenliDosya.HazirSonucu.Coktu, null); }
    }

    // Kurulan sürümü bu denemeye özel adlı sinyalle açar ve bekler. Sinyal vermeden kapanırsa bu denemede değişen her şey öncesine
    // döner: güncellemede önceki sürüm açılır, ilk kurulumda kurulan her şey kaldırılır. Süre dolduğu hâlde yeni sürüm çalışıyorsa
    // ona dokunulmaz ve ikinci kopya açılmaz; yedeği, hazır olunca yeni sürüm kendisi siler.
    public static AcilisSonucu Ac(KurulumOrtami o, Onceki on, Func<string, string[], Process?> baslat, TimeSpan sure)
    {
        var (s, kod) = Baslat(o.Exe, baslat, sure);
        switch (s)
        {
            case GuvenliDosya.HazirSonucu.Hazir:
                GuvenliDosya.Sil(GuvenliDosya.Yedek(o.Exe));
                return new(AcilisDurumu.Hazir, null, []);
            case GuvenliDosya.HazirSonucu.Baslatilamadi: return new(AcilisDurumu.Baslatilamadi, kod, []); // nedenini kendisi söyledi
            case GuvenliDosya.HazirSonucu.ZatenAcik: return new(AcilisDurumu.ZatenAcik, kod, []);
            case GuvenliDosya.HazirSonucu.OnayBekliyor: return new(AcilisDurumu.OnayBekliyor, null, []);
            case GuvenliDosya.HazirSonucu.Gecikti: return new(AcilisDurumu.Gecikti, null, []);
        }
        // Çöktü. Kilit yeniden alınır: bu arada başka bir Altıgeçit Lite açıldıysa onun dosyalarına dokunulmaz.
        List<string> d;
        using (var kilit = GuvenliDosya.Kilit.Al(o.UygulamaKilidi))
        {
            if (kilit == null) return new(AcilisDurumu.GeriDonulemedi, kod, [Dil.Sec("başka bir Altıgeçit Lite açık olduğu için dosyalara dokunulmadı", "files were left untouched because another instance of Lite is running")]);
            d = GeriAl(o, on);
        }
        if (d.Count > 0) return new(AcilisDurumu.GeriDonulemedi, kod, d);
        if (!on.ExeVardi) return new(AcilisDurumu.Kaldirildi, kod, []);
        // Dosyalar ve ayarlar doğrulanarak geri kondu. Önceki sürümün açılması ayrı bir sonuçtur.
        var onceki = Baslat(o.Exe, baslat, sure).Sonuc switch
        {
            GuvenliDosya.HazirSonucu.Hazir or GuvenliDosya.HazirSonucu.ZatenAcik => OncekiSurum.Acildi,
            GuvenliDosya.HazirSonucu.Gecikti or GuvenliDosya.HazirSonucu.OnayBekliyor => OncekiSurum.Baslatildi,
            _ => OncekiSurum.Acilamadi,
        };
        return new(AcilisDurumu.GeriDonuldu, kod, [], onceki);
    }

    // ---------------------------------------------------------------- Kaldırma

    public const string YardimciOnEk = "altigecitlite-kaldir-", YardimciAdi = "AltigecitLite-kaldir.exe", NotDosyasi = "notlar.txt", IslemDosyasi = "islem.txt";
    public static readonly string[] YardimciDosyalari = [YardimciAdi, NotDosyasi, IslemDosyasi];

    public enum KaldirmaDurumu { Basladi, KurulumSuruyor, UygulamaAcik, YardimciBaslamadi }
    public sealed record KaldirmaSonucu(KaldirmaDurumu Durum, List<string> Notlar);

    // Asıl kaldırıcı (kurulu EXE, --kaldir). Kurulum ve uygulama kilitlerini tutarken Windows'un proxy ayarını geri alır (bu
    // başarısız olursa hata fırlar, hiçbir şey silinmez), başlangıç kaydını, kısayolları ve ayar dosyalarını siler. Sonra kendini
    // bu işlem için açılan geçici klasöre kopyalayıp yardımcıyı başlatır. Program dosyaları ve Uygulamalar kaydı yardımcıya kalır.
    public static KaldirmaSonucu Kaldir(KurulumOrtami o, byte[] kendi, Action proxyTemizle, Func<string, string[], Process?> baslat)
    {
        using var kurulum = GuvenliDosya.Kilit.Al(o.KurulumKilidi);
        if (kurulum == null) return new(KaldirmaDurumu.KurulumSuruyor, []);
        using var uygulama = GuvenliDosya.Kilit.Al(o.UygulamaKilidi);
        if (uygulama == null) return new(KaldirmaDurumu.UygulamaAcik, []);
        proxyTemizle();

        var notlar = new List<string>();
        void Dene(string kimlik, string ne, Action is_)
        {
            try
            {
                o.Adim("kaldir:" + kimlik);
                is_();
            }
            catch (Exception e) when (Beklenen(e)) { notlar.Add(string.Format(Dil.Sec("Silinemedi: {0} ({1})", "Could not delete {0} ({1})"), ne, e.Message)); }
        }
        Dene("baslangic", Dil.Sec("bilgisayar açılınca başlatma kaydı", "Windows startup entry"), () => Baslangic.Ayarla(o.Exe, false, o.Defter));
        foreach (string k in o.Kisayollar)
            Dene("kisayol", KisayolAdi(k), () => { if (File.Exists(k) && string.Equals(o.KisayolHedefi(k), o.Exe, StringComparison.OrdinalIgnoreCase)) File.Delete(k); });
        Dene("ayarlar", Dil.Sec("ayar dosyaları", "settings files"), () =>
        {
            var kalanlar = Kayit.KaldirmadaTemizle();
            var yedekler = kalanlar.Where(yol => File.Exists(yol) &&
                Path.GetFileName(yol).StartsWith(SistemProxy.BozukOnEk, StringComparison.OrdinalIgnoreCase)).ToList();
            if (yedekler.Count > 0)
            {
                notlar.Add(Dil.Sec("Önceki proxy ayarını geri yüklemek için gerekebilecek yedekler silinmedi. ", "Backups that may be needed to restore your previous proxy settings were kept. ") +
                    Dil.Sec("Eski sürümlerin yedekleri açık adres içerebilir. Bu dosyaları paylaşma. ", "Older backups may contain addresses in plain text. Do not share these files. ") +
                    Dil.Sec("Yalnızca ayarının doğru olduğunu ve yedeğe ihtiyaç kalmadığını doğruladıktan sonra silebilirsin.", "Delete them only after verifying that your settings are correct and the backups are no longer needed."));
                notlar.AddRange(yedekler);
            }
            foreach (string kalan in kalanlar.Except(yedekler))
                notlar.Add(string.Format(Dil.Sec("Ayar klasöründe Altıgeçit Lite'ın tanımadığı bir dosya bırakıldı: {0}", "An unrecognized file was kept in the settings folder: {0}"), kalan));
        });

        string? gecici = null;
        try
        {
            o.Adim("kaldir:yardimci");
            gecici = Path.Combine(o.GeciciKok, YardimciOnEk + Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(gecici);
            string yardimci = Path.Combine(gecici, YardimciAdi), islem = Guid.NewGuid().ToString("N");
            File.WriteAllBytes(yardimci, kendi);
            File.WriteAllLines(Path.Combine(gecici, NotDosyasi), notlar);
            File.WriteAllText(Path.Combine(gecici, IslemDosyasi), islem);
            using var ben = Process.GetCurrentProcess();
            using var p = baslat(yardimci, ["--kaldir-son", ben.Id.ToString(), ben.StartTime.ToFileTime().ToString(), o.Klasor, KurulumOzeti(o), islem])
                ?? throw new IOException(Dil.Sec("kaldırma yardımcısı başlatılamadı", "could not start the uninstall helper"));
            return new(KaldirmaDurumu.Basladi, notlar);
        }
        catch (Exception e) when (Beklenen(e) || e is Win32Exception)
        {
            if (gecici != null)
            {
                foreach (string d in YardimciDosyalari) GuvenliDosya.Sil(Path.Combine(gecici, d));
                try { Directory.Delete(gecici); } catch (Exception x) when (Beklenen(x)) { }
            }
            notlar.Add(string.Format(Dil.Sec("Kısayollar, açılış kaydı ve ayarlar silindi ama program dosyaları silinemedi ({0}). Altıgeçit Lite Ayarlar > Uygulamalar listesinde duruyor, oradan tekrar kaldırabilirsin.", "Shortcuts, startup entry and settings were removed, but program files could not be deleted ({0}). Retry uninstalling Altıgeçit Lite from Settings > Apps."), e.Message));
            return new(KaldirmaDurumu.YardimciBaslamadi, notlar);
        }
    }

    public sealed record YardimciBilgisi(int Pid, long Acilis, string Klasor, string Ozet, string Islem);

    public static YardimciBilgisi? Ayristir(string[] args)
    {
        int i = Array.IndexOf(args, "--kaldir-son");
        if (i < 0 || i + 5 >= args.Length || !int.TryParse(args[i + 1], out int pid) || !long.TryParse(args[i + 2], out long acilis)) return null;
        string ozet = args[i + 4], islem = args[i + 5];
        if (!(ozet == "-" || ozet.Length == 64 && ozet.All(Uri.IsHexDigit)) || islem.Length != 32 || !islem.All(Uri.IsHexDigit)) return null;
        return new(pid, acilis, args[i + 3], ozet, islem);
    }

    // Yardımcı yalnızca bu işlem için açılan yerden çalışabilir: GeciciKok'un hemen altında YardimciOnEk ile başlayan bir klasör,
    // adı YardimciAdi, yanında asıl kaldırıcının yazdığı işlem kimliği. Kurulum klasörü de beklenen yer olmalı.
    public static bool YerGecerli(KurulumOrtami o, string exeYolu, YardimciBilgisi b)
    {
        try
        {
            string tam = Path.GetFullPath(exeYolu), dizin = Path.GetDirectoryName(tam)!;
            string islemDosyasi = Path.Combine(dizin, IslemDosyasi);
            return string.Equals(Path.GetDirectoryName(dizin), Path.GetFullPath(o.GeciciKok).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(dizin).StartsWith(YardimciOnEk, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(tam), YardimciAdi, StringComparison.OrdinalIgnoreCase)
                && File.Exists(islemDosyasi) && File.ReadAllText(islemDosyasi).Trim() == b.Islem
                && string.Equals(Path.GetFullPath(b.Klasor).TrimEnd('\\'), Path.GetFullPath(o.Klasor).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (Beklenen(e) || e is ArgumentException or NotSupportedException) { return false; }
    }

    // Asıl kaldırıcının kapanmasını bekler; PID açılış zamanıyla doğrulanır (başka bir programa geçtiyse beklenmez). Kapanmadıysa false.
    public static bool AnaKapandi(int pid, long acilis, TimeSpan sure)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.StartTime.ToFileTime() != acilis || p.WaitForExit(sure);
        }
        catch (Win32Exception) { return false; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return true; }
    }

    public enum SilmeDurumu { Tamam, ExeDegismis, DosyaKaldi, KayitKaldi }
    public sealed record SilmeSonucu(SilmeDurumu Durum, GuvenliDosya.SilmeSonucu? Dosyalar, string? Hata);

    // Yardımcının bir silme denemesi; kilitleri çağıran tutar. EXE, kaldırma başladığındakiyle aynı değilse (bu arada yeni bir
    // kurulum yapılmış olabilir) hiçbir şey silinmez. Kayıt yalnızca EXE yoksa silinir.
    public static SilmeSonucu Sil(KurulumOrtami o, string ozet, TimeSpan sure)
    {
        string simdiki = "-";
        try { GuvenliDosya.Tekrarla(() => simdiki = KurulumOzeti(o)); }
        catch (Exception e) when (Beklenen(e)) { return new(SilmeDurumu.DosyaKaldi, new([o.Exe], [], false), e.Message); } // kullanımda: tekrar denenebilir
        if (simdiki != ozet) return new(SilmeDurumu.ExeDegismis, null, null);
        o.Adim("son:dosyalar");
        var s = GuvenliDosya.UygulamaDosyalariniSil(o.Klasor, sure, () => KurulumOzeti(o) == ozet);
        if (s.ExeDegisti) return new(SilmeDurumu.ExeDegismis, null, null);
        if (!s.ExeYok) return new(SilmeDurumu.DosyaKaldi, s, null);
        try
        {
            o.Adim("son:kayit");
            o.Defter.AnahtarSil(KaldirmaKaydi);
        }
        catch (Exception e) when (Beklenen(e)) { return new(SilmeDurumu.KayitKaldi, s, e.Message); }
        return new(SilmeDurumu.Tamam, s, null);
    }
}

// Kurulum, açtığı yeni sürümün gerçekten çalıştığını bu sinyalle anlar. Sinyal, pencerenin mesaj döngüsü ilk kez boşa düştüğünde
// ve bir kez verilir. Ondan önce arayüzde yakalanmamış bir hata olursa (ör. pencere yüklenirken) sinyal verilmez ve cokunce çağrılır:
// Windows'un hata penceresi açık kalsaydı onun döngüsü de "boşa düşer" ve çökmüş sürüm hazır sayılırdı. Sinyalden sonraki hatalar
// Windows'un olağan hata penceresiyle gösterilir (Devam / Çık).
static class HazirSinyali
{
    public static void Bagla(string[] args, Action? sonra, Action<Exception> cokunce)
    {
        bool verildi = false;
        EventHandler? h = null;
        h = (_, _) =>
        {
            Application.Idle -= h;
            verildi = true;
            Ver(args);
            sonra?.Invoke();
        };
        Application.Idle += h;
        Application.ThreadException += (_, e) =>
        {
            if (!verildi)
            {
                Application.Idle -= h;
                cokunce(e.Exception);
                return;
            }
            using var d = new ThreadExceptionDialog(e.Exception);
            if (d.ShowDialog() == DialogResult.Abort) Application.Exit();
        };
    }

    public static bool OnayBekle(string[] args, Func<bool> sor)
    {
        if (!Say(args, "-soru")) return sor();
        try { return sor(); }
        finally { Say(args, "-yanit"); }
    }

    public static bool Ver(string[] args)
    {
        if (OlayAdi(args) is not string ad || !EventWaitHandle.TryOpenExisting(ad, out var olay)) return false;
        using (olay) olay.Set();
        return true;
    }

    static bool Say(string[] args, string ek)
    {
        if (OlayAdi(args) is not string ad || !Semaphore.TryOpenExisting(ad + ek, out var sayac)) return false;
        using (sayac) sayac.Release();
        return true;
    }

    static string? OlayAdi(string[] args)
    {
        int i = Array.IndexOf(args, "--hazir");
        return i >= 0 && i + 1 < args.Length && GuvenliDosya.HazirAdiGecerli(args[i + 1]) ? args[i + 1] : null;
    }
}
