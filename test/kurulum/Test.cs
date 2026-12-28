// 1.5.2: kurulum ve kaldırmanın çekirdeği (KurulumIslemi.cs). Her test geçici bir kökte çalışır: kurulum klasörü, kısayollar,
// ayar klasörü ve kaldırma yardımcısının geçici klasörü onun altında. Kayıt defteri bellekte (SahteDefter), kilit adları teste özel:
// gerçek kurulum klasörüne, Windows kayıt defterine, Altıgeçit'in kilitlerine ve kurulu Altıgeçit'e dokunulmaz.
// Gerçek süreç olarak yalnızca PowerShell açılır: hazır sinyali veren, belli kodla kapanan ya da kilit tutan sahte "yeni sürüm".

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

sealed class SahteDefter : IKayitDefteri
{
    readonly Dictionary<string, Dictionary<string, KayitDegeri>> anahtarlar = new(StringComparer.OrdinalIgnoreCase);
    public Func<string, bool> Bozuk = _ => false; // "yaz:<anahtar>\<ad>", "sil:...", "anahtarsil:<anahtar>" için yapay hata

    void Dene(string is_)
    {
        if (Bozuk(is_)) throw new IOException($"yapay kayıt defteri hatası: {is_}");
    }

    public KayitDegeri? Oku(string a, string ad) => anahtarlar.TryGetValue(a, out var k) && k.TryGetValue(ad, out var d) ? d : null;
    public string[]? Adlar(string a) => anahtarlar.TryGetValue(a, out var k) ? [.. k.Keys] : null;

    public void Yaz(string a, string ad, KayitDegeri d)
    {
        Dene($"yaz:{a}\\{ad}");
        if (!anahtarlar.TryGetValue(a, out var k)) anahtarlar[a] = k = new(StringComparer.OrdinalIgnoreCase);
        k[ad] = d;
    }

    public void Sil(string a, string ad)
    {
        Dene($"sil:{a}\\{ad}");
        if (anahtarlar.TryGetValue(a, out var k)) k.Remove(ad);
    }

    public void AnahtarSil(string a)
    {
        Dene($"anahtarsil:{a}");
        anahtarlar.Remove(a);
    }

    // Karşılaştırma için bütün içerik (tür ve değer, diziler içerikleriyle).
    public string Dok() => string.Join("\n", anahtarlar.OrderBy(k => k.Key, StringComparer.Ordinal).SelectMany(k =>
        new[] { $"[{k.Key}]" }.Concat(k.Value.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"  {v.Key} = {v.Value.Tur}:" + v.Value.Deger switch
        {
            byte[] b => Convert.ToHexString(b),
            string[] s => string.Join("|", s),
            var x => x.ToString(),
        }))));
}

static class Test
{
    static int kalan;
    static readonly string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    static readonly List<(int Pid, DateTime Acilis)> acilanlar = []; // Ac() süreç nesnesini kapatabilir: PID ve açılış zamanıyla izlenir

    static bool Canli((int Pid, DateTime Acilis) s)
    {
        try { using var p = Process.GetProcessById(s.Pid); return !p.HasExited && p.StartTime == s.Acilis; }
        catch (ArgumentException) { return false; }
    }

    static void Kontrol(string ad, bool sonuc, string ek = "")
    {
        if (!sonuc) kalan++;
        Console.WriteLine($"{(sonuc ? "GEÇTİ " : "KALDI ")} Kurulum: {ad}\t{ek}");
    }

    static readonly byte[] Eski = Encoding.ASCII.GetBytes("ESKI-SURUM"), Yeni = Encoding.ASCII.GetBytes("YENI-SURUM-1.5.2");

    sealed class Kok : IDisposable
    {
        public readonly string Yol = Directory.CreateTempSubdirectory("altigecit-kurulum-test-").FullName;
        public readonly SahteDefter Defter = new();
        public readonly string Id = Guid.NewGuid().ToString("N")[..12];
        public Action<string> Adim = _ => { };
        public readonly KurulumOrtami O;
        public string Ayar => Path.Combine(Yol, "ayar");
        public string ListeKaynagi => Path.Combine(Yol, "indirilen", "siteler-lite.txt");

        public Kok()
        {
            foreach (string d in new[] { "Masaustu", "Baslat", "Temp", "indirilen", "ayar" }) Directory.CreateDirectory(Path.Combine(Yol, d));
            File.WriteAllText(ListeKaynagi, "discord.com\nyeni-liste.test\n");
            Kayit.Klasor = Ayar;
            O = new KurulumOrtami
            {
                Klasor = Path.Combine(Yol, "Programs", "AltigecitLite"),
                Kisayollar = [Path.Combine(Yol, "Masaustu", "Altıgeçit Lite.lnk"), Path.Combine(Yol, "Baslat", "Altıgeçit Lite.lnk")],
                KisayolYap = (k, h) => File.WriteAllText(k, "kisayol:" + h),
                KisayolHedefi = k => File.Exists(k) ? File.ReadAllText(k).Replace("kisayol:", "") : null,
                Defter = Defter,
                UygulamaKilidi = $@"Local\AltigecitLite-test-{Id}",
                KurulumKilidi = $@"Local\AltigecitLite-test-kurulum-{Id}",
                GeciciKok = Path.Combine(Yol, "Temp"),
                Adim = a => Adim(a),
            };
        }

        // Güncelleme öncesi: kurulu eski sürüm, kullanıcının listesi, kısayollar, eski kayıt (fazladan bir değerle), başlangıç kaydı.
        public Kok Guncellemeye()
        {
            Directory.CreateDirectory(O.Klasor);
            File.WriteAllBytes(O.Exe, Eski);
            File.WriteAllText(O.Liste, "discord.com\nkullanicinin-sitesi.test\n");
            foreach (string k in O.Kisayollar) O.KisayolYap(k, O.Exe);
            foreach (var (ad, d) in KurulumIslemi.KaldirmaDegerleri(O, "1.5.1", Eski.Length)) Defter.Yaz(KurulumIslemi.KaldirmaKaydi, ad, d);
            Defter.Yaz(KurulumIslemi.KaldirmaKaydi, "OzelDeger", new("kullanıcı ekledi", RegistryValueKind.ExpandString));
            Defter.Yaz(Baslangic.Liste, Baslangic.Ad, new(Baslangic.Komut(O.Exe), RegistryValueKind.String));
            Defter.Yaz(Baslangic.Onay, Baslangic.Ad, new(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary));
            return this;
        }

        // İlk kurulum, ama EXE yokken önceki bir kurulumdan kalanlar var: liste, başka yere giden bir kısayol,
        // başka bir yolu gösteren başlangıç kaydı ve kullanıcının Görev Yöneticisi'nde kapattığı onay değeri.
        public Kok KalintiliIlkKurulumaya()
        {
            Directory.CreateDirectory(O.Klasor);
            File.WriteAllText(O.Liste, "discord.com\nonceden-kalan.test\n");
            File.WriteAllText(O.Kisayollar[0], "kisayol:C:\\Baska\\Program.exe");
            Defter.Yaz(Baslangic.Liste, Baslangic.Ad, new("\"C:\\Eski\\Yer\\AltigecitLite.exe\" --simge", RegistryValueKind.ExpandString));
            Defter.Yaz(Baslangic.Onay, Baslangic.Ad, new(new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary));
            return this;
        }

        // Dosya ve kayıt durumunun tamamı.
        public string Dok()
        {
            var r = new StringBuilder();
            foreach (string d in Directory.GetFileSystemEntries(Yol, "*", SearchOption.AllDirectories).Where(d => !d.StartsWith(Path.Combine(Yol, "Temp")))
                         .Order(StringComparer.Ordinal))
                r.AppendLine(d[Yol.Length..] + (File.Exists(d) ? " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(d)))[..16] : "/"));
            return r + Defter.Dok();
        }

        public KurulumIslemi.KurulumSonucu Kur(bool baslat = true) => KurulumIslemi.Kur(O, Yeni, "1.5.2", baslat, ListeKaynagi, _ => true);

        public void Dispose()
        {
            try { Directory.Delete(Yol, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static Process PowerShell(string komut)
    {
        var p = Process.Start(new ProcessStartInfo(ps, ["-NoProfile", "-NonInteractive", "-Command", komut])
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        acilanlar.Add((p.Id, p.StartTime));
        return p;
    }

    // Başka bir süreçte adlı kilidi tutar (iki süreçli kilit denemesi). Kilidi aldığını söyleyene kadar bekler.
    static Process KilitTut(string ad)
    {
        var p = PowerShell($"$m = New-Object System.Threading.Mutex($false, '{ad}'); [void]$m.WaitOne(); [Console]::Out.WriteLine('tamam'); [Console]::Out.Flush(); Start-Sleep 60");
        p.StandardOutput.ReadLine();
        return p;
    }

    // Kurulumun açtığı "yeni sürüm" yerine PowerShell: hazır sinyali verir, belli kodla kapanır ya da sinyalsiz bekler.
    // onceki: geri dönüşten sonra açılan önceki sürümün davranışı (ikinci çağrı); "yok" boş döner, "hata" Win32Exception verir.
    static Func<string, string[], Process?> Baslatici(string davranis, List<string[]> cagrilar, string onceki = "hazir") => (_, args) =>
    {
        cagrilar.Add(args);
        string d = cagrilar.Count == 1 ? davranis : onceki;
        if (d == "yok") return null;
        if (d == "hata") throw new System.ComponentModel.Win32Exception(5);
        return PowerShell(d switch
        {
            "hazir" => $"[void][System.Threading.EventWaitHandle]::OpenExisting('{args[1]}').Set(); Start-Sleep 60",
            "cik2" => "exit 2",
            "cik3" => "exit 3",
            "cok" => "exit 1",
            _ => "Start-Sleep 60", // gecikti: canlı ama sinyalsiz
        });
    };

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            LiteAyrimi();
            Kontrol("Tema hedefi hilalin dışını da kapsıyor", Manzara.Hedefte(new(323, 33), new(510,139))
                && Manzara.Hedefte(new(358, 33), new(510,139)) && Manzara.Hedefte(new(323, 65), new(510,139)));
            Kontrol("Tema hedefi ölçekleniyor ve tünele taşmıyor", Manzara.Hedefte(new(646, 66), new(1020,278))
                && !Manzara.Hedefte(new(802, 166), new(1020,278)) && !Manzara.Hedefte(new(152, 54), new(510,139))
                && !Manzara.Hedefte(Point.Empty, Size.Empty));
            using (var panel = new AyrintiPaneli(new Panel { Width = 200, Height = 107 }))
            {
                Kontrol("Panel başlangıçta kapalı", !panel.Visible && panel.Height == 0);
                panel.Ayarla(true, false);
                Kontrol("Panel hareket kapalıyken hemen açılıyor", panel.Visible && panel.Height >= 107);
                panel.Ayarla(false, false);
                Kontrol("Panel kapanınca yer kaplamıyor", !panel.Visible && panel.Height == 0);
            }
            KurulumAdimlari();
            GuvenliKurulum();
            GeriDonusHatalari();
            KisaKilit();
            Acilis();
            HazirSinyaliDongude();
            Kaldirma();
            Yardimci();
            Kilitler();
        }
        finally
        {
            foreach (var s in acilanlar)
                if (Canli(s))
                    try { using var p = Process.GetProcessById(s.Pid); p.Kill(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }
        return kalan == 0 ? 0 : 1;
    }

    static void GuvenliKurulum()
    {
        using (var k = new Kok())
        {
            File.WriteAllText(k.ListeKaynagi, "*");
            int soru = 0;
            var s = KurulumIslemi.Kur(k.O, Yeni, "1.6.0", true, k.ListeKaynagi, b => { soru++; return false; });
            Kontrol("ilk kurulum yanındaki yıldız listesini onaysız almıyor", soru == 1 && !File.Exists(k.O.Liste)
                && s.Durum == KurulumIslemi.KurulumDurumu.Kuruldu);
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            KurulumIslemi.KurulumSonucu s;
            using (File.Open(k.O.Liste, FileMode.Open, FileAccess.Read, FileShare.None)) s = k.Kur();
            Kontrol("okunamayan kurulu listede yazmadan duruyor", s.Onceki == null && s.Hata != null && once == k.Dok());
        }
        foreach (bool aktar in new[] { false, true })
        {
            using var k = new Kok().Guncellemeye();
            k.Adim = ad =>
            {
                if (ad != "kayit-ara") return;
                File.WriteAllText(k.O.Liste, "sonradan.test");
                File.WriteAllText(k.O.Kisayollar[0], "yeni hedef");
                k.Defter.Yaz(KurulumIslemi.KaldirmaKaydi, "DisplayVersion", new("harici", RegistryValueKind.String));
                throw new IOException("yapay hata");
            };
            var s = KurulumIslemi.Kur(k.O, Yeni, "1.6.0", true, k.ListeKaynagi, _ => aktar);
            Kontrol($"geri dönüş eşzamanlı liste, kısayol ve kayıt değişikliğini koruyor (aktarım {aktar})",
                File.ReadAllText(k.O.Liste) == "sonradan.test" && File.ReadAllText(k.O.Kisayollar[0]) == "yeni hedef"
                && k.Defter.Oku(KurulumIslemi.KaldirmaKaydi, "DisplayVersion")?.Deger as string == "harici"
                && s.Donulemeyen.Contains("site listesi") == aktar && s.Donulemeyen.Count >= 2);
        }
        using (var k = new Kok())
        {
            var ilk = k.Kur();
            string ozet = KurulumIslemi.KurulumOzeti(k.O);
            var yeni = k.Kur();
            string once = k.Dok();
            var sil = KurulumIslemi.Sil(k.O, ozet, TimeSpan.Zero);
            Kontrol("eski kaldırma isteği aynı EXE ile yeni kurulumu silemiyor", ilk.Hata == null && yeni.Hata == null
                && sil.Durum == KurulumIslemi.SilmeDurumu.ExeDegismis && once == k.Dok());
        }
    }

    // P6: her adımda yapay hata, ilk kurulum ve güncelleme ayrı. Bu denemede değişen her şey öncesine dönmeli (bayt bayt, kayıt
    // değerleri türleriyle); önceden var olanlar silinmemeli.
    static void KurulumAdimlari()
    {
        string[] adimlar = ["klasor", "exe", "liste", "kisayol1", "kisayol2", "kayit", "kayit-ara", "baslangic"];
        foreach (string tur in new[] { "güncelleme", "kalıntılı ilk kurulum", "temiz ilk kurulum" })
        {
            var hatalar = new List<string>();
            foreach (string adim in adimlar)
            {
                using var k = new Kok();
                if (tur == "güncelleme") k.Guncellemeye(); else if (tur == "kalıntılı ilk kurulum") k.KalintiliIlkKurulumaya();
                string once = k.Dok();
                k.Adim = a => { if (a == adim) throw new IOException($"yapay hata: {a}"); };
                var s = k.Kur();
                string sonra = k.Dok();
                if (s.Durum != KurulumIslemi.KurulumDurumu.GeriDonuldu || sonra != once)
                    hatalar.Add($"{adim}: {s.Durum} {string.Join(";", s.Donulemeyen)}" + (sonra != once ? $"\n--- önce\n{once}\n--- sonra\n{sonra}" : ""));
            }
            Kontrol($"{tur}: 8 adımın her birinde hata olunca her şey öncesine dönüyor", hatalar.Count == 0, string.Join(" | ", hatalar));
        }

        using (var k = new Kok().Guncellemeye())
        {
            var s = k.Kur(baslat: false);
            Kontrol("güncelleme: başarılı kurulum yeni EXE'yi, listeyi ve kaydı yazıyor, yedek .eski'de",
                s.Durum == KurulumIslemi.KurulumDurumu.Kuruldu && File.ReadAllBytes(k.O.Exe).SequenceEqual(Yeni)
                && File.ReadAllBytes(GuvenliDosya.Yedek(k.O.Exe)).SequenceEqual(Eski) && File.ReadAllText(k.O.Liste).Contains("yeni-liste")
                && k.Defter.Oku(KurulumIslemi.KaldirmaKaydi, "DisplayVersion")?.Deger as string == "1.5.2" && !Baslangic.AcikMi(k.O.Exe, k.Defter));
        }
        using (var k = new Kok().Guncellemeye())
        {
            var s = KurulumIslemi.Kur(k.O, Yeni, "1.5.2", true, k.ListeKaynagi, _ => false);
            Kontrol("güncelleme: kullanıcı 'değiştirme' derse farklı liste korunuyor", s.Durum == KurulumIslemi.KurulumDurumu.Kuruldu
                && File.ReadAllText(k.O.Liste).Contains("kullanicinin-sitesi"));
        }
    }

    // Geri dönüşün kendisi de bozulabilir: doğrulanmamış dönüş başarı sayılmaz, sağlam yedek silinmez.
    static void GeriDonusHatalari()
    {
        try
        {
            Dil.Ingilizce = true;
            using var kurulum = new Kok().Guncellemeye();
            kurulum.Adim = a => { if (a is "baslangic" or "geri:liste") throw new IOException("test"); };
            var sonuc = kurulum.Kur();
            Kontrol("dil bağımsız geri dönüş ve İngilizce hata",
                sonuc.Durum == KurulumIslemi.KurulumDurumu.GeriDonulemedi &&
                sonuc.Donulemeyen.Count == 1 && sonuc.Donulemeyen.Single().StartsWith("site list", StringComparison.Ordinal) &&
                File.ReadAllBytes(kurulum.O.Exe).SequenceEqual(Eski));
        }
        finally { Dil.Ingilizce = false; }
        using (var k = new Kok().Guncellemeye())
        {
            k.Adim = a => { if (a is "baslangic" or "geri:liste") throw new IOException($"yapay hata: {a}"); };
            var s = k.Kur();
            Kontrol("geri dönüşte site listesi geri konamazsa sonuç 'geri dönülemedi' ve listede o öğe var",
                s.Durum == KurulumIslemi.KurulumDurumu.GeriDonulemedi && s.Donulemeyen.Any(d => d.StartsWith("site listesi"))
                && s.Donulemeyen.Count == 1 && File.ReadAllBytes(k.O.Exe).SequenceEqual(Eski), string.Join(";", s.Donulemeyen));
        }
        using (var k = new Kok().Guncellemeye())
        {
            k.Adim = a => { if (a is "baslangic" or "geri:exe") throw new IOException($"yapay hata: {a}"); };
            var s = k.Kur();
            Kontrol("geri dönüşte EXE geri konamazsa önceki sürümün sağlam yedeği (.eski) silinmiyor",
                s.Durum == KurulumIslemi.KurulumDurumu.GeriDonulemedi && s.Donulemeyen.Any(d => d.StartsWith("program dosyası"))
                && File.ReadAllBytes(GuvenliDosya.Yedek(k.O.Exe)).SequenceEqual(Eski));
        }
        using (var k = new Kok().Guncellemeye())
        {
            File.WriteAllBytes(GuvenliDosya.Yedek(k.O.Exe), Encoding.ASCII.GetBytes("BOZUK-YEDEK"));
            var onceki = KurulumIslemi.Sakla(k.O);
            onceki.YeniExeOzeti = SHA256.HashData(Yeni);
            File.WriteAllBytes(k.O.Exe, Yeni); // EXE değişmiş, yedek bozuk
            var d = KurulumIslemi.GeriAl(k.O, onceki);
            Kontrol("yedek önceki sürümle aynı değilse EXE'ye dokunulmuyor ve dönüş başarı sayılmıyor",
                d.Contains("program dosyası") && File.ReadAllBytes(k.O.Exe).SequenceEqual(Yeni) && File.Exists(GuvenliDosya.Yedek(k.O.Exe)));
        }
        using (var k = new Kok().Guncellemeye())
        {
            k.Adim = a => { if (a == "kayit-ara") { k.Defter.Bozuk = i => i.EndsWith("\\DisplayVersion"); throw new IOException("yapay hata"); } };
            var s = k.Kur();
            Kontrol("kayıt yarı yazılmışken hata, kaydın geri yazımı da bozuk: 'geri dönülemedi'",
                s.Durum == KurulumIslemi.KurulumDurumu.GeriDonulemedi && s.Donulemeyen.Any(d => d.StartsWith("Uygulamalar kaydı")), string.Join(";", s.Donulemeyen));
        }
    }

    // 1.5.4: başka bir program (virüs tarayıcısı) EXE'yi kısa süre açık tutuyor.
    static void KisaKilit()
    {
        static FileStream Tut(string yol, int ms, FileShare paylasim)
        {
            var f = new FileStream(yol, FileMode.Open, FileAccess.Read, paylasim);
            _ = Task.Run(async () => { await Task.Delay(ms); f.Dispose(); });
            return f;
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            var s = k.Kur();
            Tut(k.O.Exe, 700, FileShare.Read);
            var d = KurulumIslemi.GeriAl(k.O, s.Onceki!);
            Kontrol("geri dönüş (1.5.4): EXE 0,7 sn kilitliyken de tamamlanıyor", d.Count == 0 && k.Dok() == once, string.Join(";", d));
        }
        // 1.7.6: yeniden denerken dosyayı başka bir program değiştirdiyse onun değişikliği ezilmemeli.
        foreach (string adim in new[] { "liste", "kisayol1", "exe" })
        {
            using var k = new Kok().Guncellemeye();
            string hedef = adim == "liste" ? k.O.Liste : adim == "exe" ? k.O.Exe : k.O.Kisayollar[0];
            Task? degistiren = null;
            k.Adim = a =>
            {
                if (a != adim || degistiren != null) return;
                Tut(hedef, 900, FileShare.ReadWrite);
                degistiren = Task.Run(async () =>
                {
                    await Task.Delay(400);
                    using var f = new FileStream(hedef, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                    f.Write("baskasinin"u8);
                });
            };
            var s = k.Kur();
            degistiren!.Wait();
            Kontrol($"kurulum (1.7.6): beklerken değişen dosyanın üzerine yazılmıyor ({adim})", s.Durum != KurulumIslemi.KurulumDurumu.Kuruldu
                && File.ReadAllText(hedef) == "baskasinin", $"({s.Durum}, {s.Hata})");
        }
        // 1.7.5: aynı durum kısayollarda ve site listesinde kurulumu durduruyordu.
        using (var k = new Kok().Guncellemeye())
        {
            k.Adim = a =>
            {
                if (a == "liste") Tut(k.O.Liste, 500, FileShare.Read);
                if (a == "kisayol1") Tut(k.O.Kisayollar[0], 500, FileShare.Read);
            };
            var s = k.Kur();
            Kontrol("kurulum (1.7.5): site listesi ve kısayol 0,5 sn kilitliyken de tamamlanıyor", s.Durum == KurulumIslemi.KurulumDurumu.Kuruldu, s.Hata ?? "");
        }
        using (var k = new Kok().Guncellemeye())
        {
            string ozet = KurulumIslemi.KurulumOzeti(k.O);
            var f = new FileStream(k.O.Exe, FileMode.Open, FileAccess.Read, FileShare.None);
            var s = KurulumIslemi.Sil(k.O, ozet, TimeSpan.Zero);
            f.Dispose();
            var s2 = KurulumIslemi.Sil(k.O, ozet, TimeSpan.FromSeconds(1));
            Kontrol("kaldırma yardımcısı (1.5.4): kilitli EXE çökertmiyor, 'dosya kaldı' deyip tekrar denenebiliyor",
                s.Durum == KurulumIslemi.SilmeDurumu.DosyaKaldi && s.Dosyalar!.Silinemeyen.Count == 1 && s2.Durum == KurulumIslemi.SilmeDurumu.Tamam, $"({s.Durum}, {s2.Durum})");
        }
    }

    // Yeni sürümün açılışı: hazır, başlatılamadı (2), zaten açık (3), çöktü ve gecikti ayrı sonuçlar.
    static void Acilis()
    {
        var bekleme = TimeSpan.FromSeconds(20);
        foreach (var (davranis, beklenen) in new[] { ("hazir", KurulumIslemi.AcilisDurumu.Hazir), ("cik2", KurulumIslemi.AcilisDurumu.Baslatilamadi),
                     ("cik3", KurulumIslemi.AcilisDurumu.ZatenAcik) })
        {
            using var k = new Kok().Guncellemeye();
            var s = k.Kur();
            var cagri = new List<string[]>();
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici(davranis, cagri), bekleme);
            bool yedek = File.Exists(GuvenliDosya.Yedek(k.O.Exe));
            Kontrol($"açılış: {davranis} -> {beklenen}, yeni sürüm yerinde" + (davranis == "hazir" ? ", yedek silindi" : ""),
                a.Durum == beklenen && cagri.Count == 1 && File.ReadAllBytes(k.O.Exe).SequenceEqual(Yeni) && yedek == (davranis != "hazir"),
                $"({a.Durum}, {a.CikisKodu}, kurulum={s.Durum}, çağrı={cagri.Count}, yeni={File.ReadAllBytes(k.O.Exe).SequenceEqual(Yeni)}, yedek={yedek})");
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            var s = k.Kur();
            var cagri = new List<string[]>();
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici("cok", cagri), bekleme);
            Kontrol("açılış: güncellemede yeni sürüm sinyalsiz çökünce her şey öncesine dönüyor ve önceki sürüm açılıyor",
                a.Durum == KurulumIslemi.AcilisDurumu.GeriDonuldu && a.CikisKodu == 1 && k.Dok() == once && cagri.Count == 2 && a.Onceki == KurulumIslemi.OncekiSurum.Acildi,
                $"({a.Durum}, {string.Join(";", a.Donulemeyen)})");
        }
        // 1.5.3: dosyalar geri kondu ama önceki sürüm açılamadıysa "açıldı" denmemeli.
        foreach (var (onceki, beklenen, sn) in new[] { ("hata", KurulumIslemi.OncekiSurum.Acilamadi, 20), ("yok", KurulumIslemi.OncekiSurum.Acilamadi, 20),
                     ("cok", KurulumIslemi.OncekiSurum.Acilamadi, 20), ("sinyalsiz", KurulumIslemi.OncekiSurum.Baslatildi, 3) })
        {
            using var k = new Kok().Guncellemeye();
            string once = k.Dok();
            var s = k.Kur();
            var cagri = new List<string[]>();
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici("cok", cagri, onceki), TimeSpan.FromSeconds(sn));
            Kontrol($"açılış (1.5.3): geri dönüldü, önceki sürüm '{onceki}': {beklenen}",
                a.Durum == KurulumIslemi.AcilisDurumu.GeriDonuldu && a.Onceki == beklenen && cagri.Count == 2 && k.Dok() == once,
                $"({a.Durum}, {a.Onceki}, ilk çıkış={a.CikisKodu}, çağrı={cagri.Count}, kurulum={s.Durum}, geri alınamayan={string.Join(", ", a.Donulemeyen)})");
        }
        using (var k = new Kok().KalintiliIlkKurulumaya())
        {
            string once = k.Dok();
            var s = k.Kur();
            var cagri = new List<string[]>();
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici("cok", cagri), bekleme);
            Kontrol("açılış: ilk kurulumda çökünce yalnızca bu denemenin öğeleri kaldırılıyor, öncekiler eski hâlinde",
                a.Durum == KurulumIslemi.AcilisDurumu.Kaldirildi && k.Dok() == once && cagri.Count == 1, $"({a.Durum})");
        }
        using (var k = new Kok().Guncellemeye())
        {
            var s = k.Kur();
            var cagri = new List<string[]>();
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici("gecikti", cagri), TimeSpan.FromSeconds(2));
            Kontrol("açılış: süre dolduğunda canlı yeni sürüme dokunulmuyor, ikinci kopya açılmıyor, yedek duruyor",
                a.Durum == KurulumIslemi.AcilisDurumu.Gecikti && cagri.Count == 1 && Canli(acilanlar[^1]) && File.Exists(GuvenliDosya.Yedek(k.O.Exe)));
        }
        using (var k = new Kok().Guncellemeye())
        {
            var s = k.Kur();
            var tutan = KilitTut(k.O.UygulamaKilidi); // çöktükten sonra başka bir Altıgeçit açılmış
            var a = KurulumIslemi.Ac(k.O, s.Onceki!, Baslatici("cok", []), bekleme);
            Kontrol("açılış: çöküşten sonra başka bir Altıgeçit kilidi tutuyorsa dosyalara dokunulmuyor",
                a.Durum == KurulumIslemi.AcilisDurumu.GeriDonulemedi && File.ReadAllBytes(k.O.Exe).SequenceEqual(Yeni), $"({a.Durum})");
            tutan.Kill();
        }
    }

    // Hazır sinyali pencere döngüsü çalışınca ve bir kez.
    static void HazirSinyaliDongude()
    {
        static void Sta(Action a)
        {
            Exception? h = null;
            var t = new Thread(() => { try { a(); } catch (Exception e) { h = e; } });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (h != null) throw h;
        }
        Form Kapanan(int ms)
        {
            var f = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
            var z = new System.Windows.Forms.Timer { Interval = ms };
            z.Tick += (_, _) => { z.Stop(); f.Close(); };
            f.Load += (_, _) => z.Start();
            return f;
        }
        var (olay, ad) = GuvenliDosya.HazirOlayi();
        using (olay)
        {
            int kez = 0;
            Exception? cokme = null;
            Sta(() =>
            {
                HazirSinyali.Bagla(["--hazir", ad], () => kez++, e => { cokme = e; Application.ExitThread(); });
                var f = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
                f.Load += (_, _) => throw new InvalidOperationException("pencere yüklenirken çöktü");
                Application.Run(f);
            });
            Kontrol("hazır sinyali: pencere yüklenirken çökerse sinyal verilmiyor, çöküş bildiriliyor",
                cokme?.Message == "pencere yüklenirken çöktü" && !olay.WaitOne(0) && kez == 0, $"({cokme?.Message}, {kez})");
        }
        (olay, ad) = GuvenliDosya.HazirOlayi();
        using (olay)
        {
            int kez = 0;
            Sta(() =>
            {
                HazirSinyali.Bagla(["--hazir", ad], () => kez++, _ => { });
                Application.Run(Kapanan(300));
                Application.Run(Kapanan(300)); // ikinci döngü: abonelik kalktıysa bir daha verilmez
            });
            Kontrol("hazır sinyali: döngü çalışınca bir kez veriliyor, abonelik kalkıyor", olay.WaitOne(0) && kez == 1, $"({kez} kez)");
        }
        // Aynı süreçte sahte onay, gerçek adlı olaylar. Onay penceresi tek başına
        // hazır sayılmamalı. 25 ms sınırını aşan bir kullanıcı yanıtı denenir.
        (olay, ad) = GuvenliDosya.HazirOlayi();
        using (olay)
        using (var soru = new EventWaitHandle(false, EventResetMode.ManualReset, ad + "-soru"))
        using (var yanit = new EventWaitHandle(false, EventResetMode.ManualReset, ad + "-yanit"))
        using (var surec = Process.GetCurrentProcess())
        {
            string[] args = ["--hazir", ad];
            soru.Set();
            bool sinir = GuvenliDosya.HazirBekle(surec, olay, TimeSpan.Zero, soru, yanit, TimeSpan.FromMilliseconds(20))
                == GuvenliDosya.HazirSonucu.OnayBekliyor;
            Kontrol("onay: yanıtsız soru sınırlı beklenir ve hazır sayılmaz", sinir && !olay.WaitOne(0) && !yanit.WaitOne(0));
            soru.Reset();
            var sonuc = Task.Run(() => HazirSinyali.OnayBekle(args, () => { Thread.Sleep(120); return true; })
                && HazirSinyali.Ver(args));
            bool soruldu = soru.WaitOne(3000);
            var bekle = GuvenliDosya.HazirBekle(surec, olay, TimeSpan.FromMilliseconds(25), soru, yanit);
            Kontrol("onay: kullanıcı yanıtı açılış süresini tüketmez", soruldu && sonuc.Result
                && bekle == GuvenliDosya.HazirSonucu.Hazir);
            olay.Reset();
            yanit.Reset();
            soru.Reset();
            bool red = !HazirSinyali.OnayBekle(args, () => false);
            Kontrol("onay: ret hazır sayılmaz ve süre yeniden işler", red && soru.WaitOne(0) && yanit.WaitOne(0)
                && GuvenliDosya.HazirBekle(surec, olay, TimeSpan.FromMilliseconds(25), soru, yanit) == GuvenliDosya.HazirSonucu.Gecikti);
            foreach (int kod in new[] { 1, GuvenliDosya.BaslatilamadiKodu })
            {
                soru.Reset();
                yanit.Reset();
                using var cocuk = PowerShell($"$ErrorActionPreference = 'Stop'; if (-not [System.Threading.EventWaitHandle]::OpenExisting('{ad}-soru').Set()) {{ exit 9 }}; exit {kod}");
                var gercek = GuvenliDosya.HazirBekle(cocuk, olay, TimeSpan.FromSeconds(15), soru, yanit, TimeSpan.FromSeconds(5));
                Kontrol($"onay: yanıt sinyali gelmeden alt süreç çıkarsa kod {kod} tanınır", !yanit.WaitOne(0)
                    && gercek == (kod == 1 ? GuvenliDosya.HazirSonucu.Coktu : GuvenliDosya.HazirSonucu.Baslatilamadi));
            }
        }
        // 1.7.6: onaydan sonra bir hata penceresi daha çıkabilir. İkincisi okunurken de süre işlememeli.
        (olay, ad) = GuvenliDosya.HazirOlayi();
        using (olay)
        using (var soru = new EventWaitHandle(false, EventResetMode.ManualReset, ad + "-soru"))
        using (var yanit = new EventWaitHandle(false, EventResetMode.ManualReset, ad + "-yanit"))
        using (var surec = Process.GetCurrentProcess())
        {
            string[] args = ["--hazir", ad];
            var iki = Task.Run(() =>
            {
                HazirSinyali.OnayBekle(args, () => { Thread.Sleep(150); return true; });
                HazirSinyali.OnayBekle(args, () => { Thread.Sleep(2500); return false; });
                HazirSinyali.Ver(args);
            });
            var s = GuvenliDosya.HazirBekle(surec, olay, TimeSpan.FromSeconds(1.2), soru, yanit);
            iki.Wait();
            Kontrol("onay: ikinci pencere de açılış süresini tüketmez", s == GuvenliDosya.HazirSonucu.Hazir, $"({s})");
        }
        Kontrol("hazır sinyali: geçersiz ad işaretlenmiyor", !HazirSinyali.Ver(["--hazir", @"Global\baska"]) && !HazirSinyali.Ver(["--hazir"]));
    }

    // P1: kaldırma. Asıl kaldırıcı ayarları temizler, program dosyalarını ve kaydı yardımcıya bırakır.
    static void LiteAyrimi()
    {
        using var k = new Kok();
        const string eski = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Altigecit";
        k.Defter.Yaz(eski, "DisplayName", new("Klasik", RegistryValueKind.String));
        string program = Path.Combine(k.Yol, "eski kurulum", "Altigecit.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        Kontrol("Klasik kayıt yoksa başlangıç serbest", !Baslangic.KlasikKaydiVar(k.Defter));
        k.Defter.Yaz(Baslangic.Liste, "Altigecit", new(Baslangic.Komut(program), RegistryValueKind.String));
        Kontrol("Silinmiş klasik EXE başlangıcı engellemiyor", !Baslangic.KlasikKaydiVar(k.Defter));
        File.WriteAllText(program, "sahte");
        Kontrol("Etkin klasik başlangıç çakışması algılanıyor", Baslangic.KlasikKaydiVar(k.Defter));
        k.Defter.Yaz(Baslangic.Onay, "Altigecit", new(new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary));
        Kontrol("Devre dışı klasik başlangıç Lite'ı engellemiyor", !Baslangic.KlasikKaydiVar(k.Defter));
        k.Defter.Yaz(Baslangic.Onay, "Altigecit", new(new byte[] { 2, 0, 0, 0 }, RegistryValueKind.Binary));
        string once = k.Defter.Dok();
        bool klasik = Baslangic.KlasikKaydiVar(k.Defter);
        k.Kur();
        Kontrol("Lite bağımsız kayıtla kuruluyor", klasik && Baslangic.Ad == "AltigecitLite"
            && Path.GetFileName(k.O.Exe) == "AltigecitLite.exe" && File.Exists(k.O.Exe)
            && k.Defter.Oku(KurulumIslemi.KaldirmaKaydi, "DisplayName")?.Deger as string == "Altıgeçit Lite"
            && k.Defter.Oku(eski, "DisplayName")?.Deger as string == "Klasik");
        File.WriteAllText(Kayit.Yol("tema.txt"), "gece");
        var sonuc = KurulumIslemi.Kaldir(k.O, Yeni, () => {}, (_, _) => Process.GetCurrentProcess());
        var sil = KurulumIslemi.Sil(k.O, KurulumIslemi.KurulumOzeti(k.O), TimeSpan.FromSeconds(1));
        Kontrol("Lite kaldırılınca klasik kayıtlar korunuyor", sonuc.Durum == KurulumIslemi.KaldirmaDurumu.Basladi
            && sil.Durum == KurulumIslemi.SilmeDurumu.Tamam && k.Defter.Dok() == once && !File.Exists(Kayit.Yol("tema.txt")));
        Kontrol("Yardım süreç denetiminin sınırlarını açıklıyor",
            BaglantiYardimi.Metin(Yonlendirme.Etkin, true).Contains("çakışma kanıtı değildir")
            && BaglantiYardimi.Metin(Yonlendirme.Degisti, false).Contains("görünmüyor")
            && BaglantiYardimi.Metin(Yonlendirme.Okunamadi, null).Contains("denetlenemedi")
            && BaglantiYardimi.Durum(8881, true) == Yonlendirme.Deneme);
    }

    static void Kaldirma()
    {
        using (var k = new Kok().Guncellemeye())
        {
            string ad = Path.Combine(k.Ayar, SistemProxy.BozukOnEk + "1.txt");
            File.WriteAllText(ad, "yedek-icerigi-gizli");
            string? not = null;
            var s = KurulumIslemi.Kaldir(k.O, Yeni, () => {}, (exe, _) =>
            {
                not = File.ReadAllText(Path.Combine(Path.GetDirectoryName(exe)!, KurulumIslemi.NotDosyasi));
                return Process.GetCurrentProcess();
            });
            Kontrol("kaldırma: kurtarma yedeğinin konumu ve gizlilik uyarısı yardımcıya gidiyor",
                s.Durum == KurulumIslemi.KaldirmaDurumu.Basladi && not != null && not.Contains(ad)
                && not.Contains("paylaşma") && not.Contains("geri yükle") && !not.Contains("yedek-icerigi-gizli")
                && File.ReadAllText(ad) == "yedek-icerigi-gizli");
        }
        using (var k = new Kok())
        {
            foreach (string ad in new[] { "eski-proxy.txt", "eski-proxy.txt.tmp", "otomatik-yakalama-kapali.txt", "otomatik-yakalama-kapali.txt.tmp",
                         "unrelated-report.tmp", "notum.txt", SistemProxy.BozukOnEk + "1.txt" })
                File.WriteAllText(Path.Combine(k.Ayar, ad), "x");
            Directory.CreateDirectory(Path.Combine(k.Ayar, "alt-klasor"));
            var kalan = Kayit.KaldirmadaTemizle().Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
            Kontrol("ayar klasörü: yalnızca bilinen tam adlar siliniyor; yabancı .tmp, metin, alt klasör ve bozuk yedek kalıyor",
                kalan.SequenceEqual(new[] { "alt-klasor", SistemProxy.BozukOnEk + "1.txt", "notum.txt", "unrelated-report.tmp" }.Order(StringComparer.Ordinal)),
                string.Join(",", kalan));
        }
        using (var k = new Kok().Guncellemeye())
        {
            File.WriteAllText(Path.Combine(k.Yol, "Baslat", "Altıgeçit Lite.lnk"), "kisayol:C:\\Baska\\Program.exe"); // başka programa giden kısayol
            File.WriteAllText(Path.Combine(k.Ayar, "eski-proxy.txt"), "v2");
            int proxy = 0;
            var cagri = new List<string[]>();
            string? yardimci = null;
            var s = KurulumIslemi.Kaldir(k.O, Yeni, () => proxy++, (exe, a) => { yardimci = exe; cagri.Add(a); return Process.GetCurrentProcess(); });
            var b = KurulumIslemi.Ayristir(cagri.FirstOrDefault() ?? []);
            Kontrol("kaldırma: ayarlar temizleniyor, program dosyaları ve Uygulamalar kaydı yardımcıya kalıyor",
                s.Durum == KurulumIslemi.KaldirmaDurumu.Basladi && proxy == 1 && File.Exists(k.O.Exe) && k.Defter.Adlar(KurulumIslemi.KaldirmaKaydi) != null
                && k.Defter.Oku(Baslangic.Liste, Baslangic.Ad) == null && k.Defter.Oku(Baslangic.Onay, Baslangic.Ad) == null
                && !File.Exists(k.O.Kisayollar[0]) && File.Exists(k.O.Kisayollar[1]) && !Directory.Exists(k.Ayar));
            Kontrol("kaldırma: yardımcı bu işlem için açılan klasörde, kimliği ve EXE özetiyle başlatılıyor",
                b != null && yardimci != null && KurulumIslemi.YerGecerli(k.O, yardimci, b) && b.Ozet == KurulumIslemi.KurulumOzeti(k.O)
                && File.ReadAllBytes(yardimci).SequenceEqual(Yeni) && File.Exists(Path.Combine(Path.GetDirectoryName(yardimci)!, KurulumIslemi.NotDosyasi)));
        }
        using (var k = new Kok().Guncellemeye())
        {
            var s = KurulumIslemi.Kaldir(k.O, Yeni, () => { }, (_, _) => null);
            Kontrol("kaldırma: yardımcı başlamazsa başarı denmiyor, kayıt duruyor, geçici klasör temizleniyor",
                s.Durum == KurulumIslemi.KaldirmaDurumu.YardimciBaslamadi && k.Defter.Adlar(KurulumIslemi.KaldirmaKaydi) != null && File.Exists(k.O.Exe)
                && Directory.GetFileSystemEntries(k.O.GeciciKok).Length == 0 && s.Notlar.Any(n => n.Contains("Ayarlar > Uygulamalar")));
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            bool firladi = false;
            try { KurulumIslemi.Kaldir(k.O, Yeni, () => throw new IOException("proxy geri alınamadı"), (_, _) => null); }
            catch (IOException) { firladi = true; }
            Kontrol("kaldırma: Windows'un proxy ayarı geri alınamazsa hiçbir şey silinmiyor", firladi && k.Dok() == once);
        }
    }

    // Kaldırma yardımcısı: yer doğrulaması, bekleme, silme sırası ve kendi temizliği.
    static void Yardimci()
    {
        using (var k = new Kok().Guncellemeye())
        {
            string islem = Guid.NewGuid().ToString("N");
            string Hazirla(string kokYolu, string klasorAdi, string exeAdi, string? yazilanIslem)
            {
                string d = Path.Combine(kokYolu, klasorAdi);
                Directory.CreateDirectory(d);
                if (yazilanIslem != null) File.WriteAllText(Path.Combine(d, KurulumIslemi.IslemDosyasi), yazilanIslem);
                return Path.Combine(d, exeAdi);
            }
            var b = new KurulumIslemi.YardimciBilgisi(1, 1, k.O.Klasor, KurulumIslemi.KurulumOzeti(k.O), islem);
            bool Gecerli(string yol, KurulumIslemi.YardimciBilgisi? x = null) => KurulumIslemi.YerGecerli(k.O, yol, x ?? b);
            string indirilen = Path.Combine(k.Yol, "indirilen");
            Kontrol("yardımcı yeri: doğru yer kabul ediliyor", Gecerli(Hazirla(k.O.GeciciKok, "altigecitlite-kaldir-abc", KurulumIslemi.YardimciAdi, islem)));
            Kontrol("yardımcı yeri: İndirilenler gibi başka bir klasörden çalışınca reddediliyor",
                !Gecerli(Hazirla(indirilen, "altigecitlite-kaldir-abc", KurulumIslemi.YardimciAdi, islem)) && !Gecerli(Path.Combine(indirilen, KurulumIslemi.YardimciAdi)));
            Kontrol("yardımcı yeri: yanlış klasör adı, yanlış EXE adı, eksik ya da başka işlem kimliği reddediliyor",
                !Gecerli(Hazirla(k.O.GeciciKok, "baska-klasor", KurulumIslemi.YardimciAdi, islem))
                && !Gecerli(Hazirla(k.O.GeciciKok, "altigecitlite-kaldir-x1", "AltigecitLite.exe", islem))
                && !Gecerli(Hazirla(k.O.GeciciKok, "altigecitlite-kaldir-x2", KurulumIslemi.YardimciAdi, null))
                && !Gecerli(Hazirla(k.O.GeciciKok, "altigecitlite-kaldir-x3", KurulumIslemi.YardimciAdi, Guid.NewGuid().ToString("N"))));
            Kontrol("yardımcı yeri: kurulum klasörü beklenen yer değilse reddediliyor",
                !Gecerli(Hazirla(k.O.GeciciKok, "altigecitlite-kaldir-x4", KurulumIslemi.YardimciAdi, islem), b with { Klasor = indirilen }));
            Kontrol("yardımcı bilgisi: eksik ya da bozuk bağımsız değişkenler reddediliyor",
                KurulumIslemi.Ayristir(["--kaldir-son", "1", "2", "C:\\x"]) == null && KurulumIslemi.Ayristir(["--kaldir-son", "1", "2", "C:\\x", "zz", islem]) == null
                && KurulumIslemi.Ayristir(["--kaldir-son", "1", "2", "C:\\x", "-", islem]) != null);
        }

        // Kilitli yan dosya: EXE ve kayıt korunuyor, kilit kalkınca aynı yolla ikinci deneme tamamlanıyor.
        using (var k = new Kok().Guncellemeye())
        {
            string ozet = KurulumIslemi.KurulumOzeti(k.O);
            KurulumIslemi.SilmeSonucu ilk;
            using (new FileStream(k.O.Liste, FileMode.Open, FileAccess.Read, FileShare.None))
                ilk = KurulumIslemi.Sil(k.O, ozet, TimeSpan.Zero);
            Kontrol("yardımcı: yan dosya kilitliyken EXE ve Uygulamalar kaydı korunuyor",
                ilk.Durum == KurulumIslemi.SilmeDurumu.DosyaKaldi && File.Exists(k.O.Exe) && k.Defter.Adlar(KurulumIslemi.KaldirmaKaydi) != null
                && ilk.Dosyalar!.Silinemeyen.SequenceEqual([k.O.Liste]) && ilk.Dosyalar.Korunan.Count == 0, string.Join(",", ilk.Dosyalar?.Korunan ?? []));
            var ikinci = KurulumIslemi.Sil(k.O, ozet, TimeSpan.FromSeconds(2));
            Kontrol("yardımcı: kilit kalkınca ikinci deneme tamamlanıyor: dosyalar, klasör ve kayıt siliniyor",
                ikinci.Durum == KurulumIslemi.SilmeDurumu.Tamam && !Directory.Exists(k.O.Klasor) && k.Defter.Adlar(KurulumIslemi.KaldirmaKaydi) == null);
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            var s = KurulumIslemi.Sil(k.O, Convert.ToHexString(SHA256.HashData(Yeni)), TimeSpan.Zero); // kaldırma başladığındaki EXE başkaydı
            Kontrol("yardımcı: EXE bu arada değiştiyse (yeni kurulum) hiçbir şey silinmiyor", s.Durum == KurulumIslemi.SilmeDurumu.ExeDegismis && k.Dok() == once);
        }
        using (var k = new Kok().Guncellemeye())
        {
            k.Defter.Bozuk = i => i.StartsWith("anahtarsil:");
            var s = KurulumIslemi.Sil(k.O, KurulumIslemi.KurulumOzeti(k.O), TimeSpan.Zero);
            Kontrol("yardımcı: dosyalar silinip kayıt silinemezse eksik durum ayrıca bildiriliyor",
                s.Durum == KurulumIslemi.SilmeDurumu.KayitKaldi && !File.Exists(k.O.Exe) && s.Hata != null);
        }
        using (var k = new Kok().Guncellemeye())
        {
            File.WriteAllText(Path.Combine(k.O.Klasor, "kullanici-notu.txt"), "benim");
            var s = KurulumIslemi.Sil(k.O, KurulumIslemi.KurulumOzeti(k.O), TimeSpan.Zero);
            Kontrol("yardımcı: kurulum klasöründeki yabancı dosya başarısızlık değil, korunuyor",
                s.Durum == KurulumIslemi.SilmeDurumu.Tamam && File.Exists(Path.Combine(k.O.Klasor, "kullanici-notu.txt")) && s.Dosyalar!.Korunan.Count == 1);
        }

        // Asıl kaldırıcının kapanmasını bekleme: süre dolarsa silmeye geçilmez.
        var uyuyan = PowerShell("Start-Sleep 30");
        long acilis = uyuyan.StartTime.ToFileTime();
        Kontrol("yardımcı: asıl kaldırıcı süresinde kapanmazsa 'kapanmadı' (silmeye geçilmez)", !KurulumIslemi.AnaKapandi(uyuyan.Id, acilis, TimeSpan.FromMilliseconds(300)));
        Kontrol("yardımcı: PID başka bir programa geçtiyse beklenmiyor", KurulumIslemi.AnaKapandi(uyuyan.Id, acilis + 1, TimeSpan.FromSeconds(5)));
        uyuyan.Kill();
        uyuyan.WaitForExit();
        Kontrol("yardımcı: kapanmış kaldırıcı beklenmiyor", KurulumIslemi.AnaKapandi(uyuyan.Id, acilis, TimeSpan.FromSeconds(5)));

        // Kendi temizliği: gerçek PowerShell komutu, geçici klasörde.
        using (var k = new Kok())
        {
            var bitmis = PowerShell("exit 0");
            bitmis.WaitForExit();
            string Klasor(string ad, bool fazla)
            {
                string d = Path.Combine(k.O.GeciciKok, ad);
                Directory.CreateDirectory(d);
                foreach (string f in KurulumIslemi.YardimciDosyalari) File.WriteAllText(Path.Combine(d, f), "x");
                if (fazla) { File.WriteAllText(Path.Combine(d, "baska-dosya.txt"), "korunmalı"); Directory.CreateDirectory(Path.Combine(d, "alt")); }
                using var p = Process.Start(GuvenliDosya.KendiniSilme(bitmis.Id, d, KurulumIslemi.YardimciDosyalari))!;
                p.WaitForExit(30_000);
                return d;
            }
            // PowerShell ’ gibi tırnakları da metin sonu sayar: kullanıcı adında geçebilir (1.7.5).
            string temiz = Klasor("altigecitlite-kaldir-te’mi'z", false), fazlali = Klasor("altigecitlite-kaldir-fazla", true);
            Kontrol("yardımcının temizliği: yalnızca kendi dosyaları varsa klasör siliniyor", !Directory.Exists(temiz));
            Kontrol("yardımcının temizliği: tanınmayan dosya ve alt klasör kalıyor, klasör silinmiyor",
                Directory.Exists(fazlali) && File.Exists(Path.Combine(fazlali, "baska-dosya.txt")) && Directory.Exists(Path.Combine(fazlali, "alt"))
                && KurulumIslemi.YardimciDosyalari.All(f => !File.Exists(Path.Combine(fazlali, f))));
        }
    }

    // Kilitler iki süreçle: başka bir süreç uygulama ya da kurulum kilidini tutarken kurulum ve kaldırma hiçbir şeye dokunmuyor.
    static void Kilitler()
    {
        // 1.7.5: kilidi yönetici olarak açılmış bir kopya tutuyorsa Windows erişimi reddeder. Çökmek yerine "tutuluyor" sayılmalı.
        string kapali = @"Local\AltigecitLite-deneme-" + Guid.NewGuid().ToString("N");
        var izin = new System.Security.AccessControl.MutexSecurity();
        izin.AddAccessRule(new(System.Security.Principal.WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.MutexRights.FullControl,
            System.Security.AccessControl.AccessControlType.Deny));
        using (MutexAcl.Create(false, kapali, out _, izin))
        {
            bool tutuluyor;
            try { tutuluyor = GuvenliDosya.Kilit.Al(kapali) == null; } catch (UnauthorizedAccessException) { tutuluyor = false; }
            Kontrol("kilit: erişimi reddedilen kilit çökertmiyor, tutuluyor sayılıyor", tutuluyor && GuvenliDosya.Kilit.Var(kapali)
                && !GuvenliDosya.Kilit.Var(kapali + "-yok"));
        }
        var defter = new SahteDefter();
        Baslangic.Ayarla(@"C:\Deneme\AltigecitLite.exe", true, defter);
        bool acik = Baslangic.AcikMi(@"c:\deneme\altigecitlite.exe", defter), baska = Baslangic.AcikMi(@"C:\Baska\AltigecitLite.exe", defter);
        Baslangic.Ayarla(@"c:\deneme\altigecitlite.exe", false, defter);
        Kontrol("başlangıç: kayıttaki yol harf büyüklüğü farklı olsa da tanınıyor ve siliniyor", acik && !baska && defter.Oku(Baslangic.Liste, Baslangic.Ad) == null);
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            var tutan = KilitTut(k.O.UygulamaKilidi);
            var kur = k.Kur();
            var kal = KurulumIslemi.Kaldir(k.O, Yeni, () => throw new InvalidOperationException("çağrılmamalı"), (_, _) => null);
            bool alinamadi = GuvenliDosya.Kilit.Al(k.O.UygulamaKilidi) == null;
            Kontrol("kilit: Altıgeçit açıkken (başka süreç tutuyor) kurulum ve kaldırma hiçbir şeye dokunmuyor, yardımcı da kilidi alamıyor",
                kur.Durum == KurulumIslemi.KurulumDurumu.UygulamaAcik && kal.Durum == KurulumIslemi.KaldirmaDurumu.UygulamaAcik && alinamadi && k.Dok() == once);
            tutan.Kill();
            tutan.WaitForExit();
            using var sonra = GuvenliDosya.Kilit.Al(k.O.UygulamaKilidi);
            Kontrol("kilit: tutan süreç kapanınca (bırakmadan da) kilit alınabiliyor", sonra != null);
        }
        using (var k = new Kok().Guncellemeye())
        {
            string once = k.Dok();
            var tutan = KilitTut(k.O.KurulumKilidi);
            var kal = KurulumIslemi.Kaldir(k.O, Yeni, () => throw new InvalidOperationException("çağrılmamalı"), (_, _) => null);
            Kontrol("kilit: kurulum sürerken kaldırma başlamıyor", kal.Durum == KurulumIslemi.KaldirmaDurumu.KurulumSuruyor && k.Dok() == once);
            tutan.Kill();
        }
        using (var k = new Kok())
        {
            var bir = GuvenliDosya.Kilit.Al(k.O.UygulamaKilidi);
            using var uyari = Mutex.OpenExisting(k.O.UygulamaKilidi);
            bool DigerIsParcacigiAlabilir()
            {
                bool aldi = false;
                var t = new Thread(() => { using var kilit = GuvenliDosya.Kilit.Al(k.O.UygulamaKilidi); aldi = kilit != null; });
                t.Start();
                t.Join();
                return aldi;
            }
            Kontrol("kilit: kurulum sürerken açılan normal Altıgeçit 'ilk' sayılmıyor (aynı ad)", bir != null && !DigerIsParcacigiAlabilir());
            bir?.Dispose();
            Kontrol("kilit: uyarı açık kalsa bile sahip çıkınca yeni uygulama başlayabilir", DigerIsParcacigiAlabilir());
        }
    }
}
