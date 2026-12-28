// Windows proxy ayarının değiştirilmesi, geri alınması ve zorla kapanma sonrası kurtarılması.
// Çalıştırma: dotnet run --project test/proxy-ayari

using System.Reflection;
using System.Security.Cryptography;
using System.Text;

static class WinInet // sahte Windows: ayar yalnızca bellekte
{
    public static int Bayrak;
    public static string? Adres;
    public static bool YazarkenOl; // kayıt yazıldıktan sonra, ayar değişmeden önce zorla kapanma
    public static bool OkumaHatasi, YazmaHatasi;
    public static (int Bayrak, string? Adres) Oku() =>
        OkumaHatasi ? throw new System.ComponentModel.Win32Exception(5) : (Bayrak, Adres);
    public static void Yaz(int bayrak, string? adres)
    {
        if (YazmaHatasi) throw new System.ComponentModel.Win32Exception(5);
        if (YazarkenOl) throw new OperationCanceledException();
        (Bayrak, Adres) = (bayrak, adres);
    }
}

static class Test
{
    const string P8881 = "http://127.0.0.1:8881/altigecit-lite.pac", P9000 = "http://127.0.0.1:9000/altigecit-lite.pac";
    const string Okul = "http://okul.test/ayar.pac", Baska = "http://127.0.0.1:1080/proxy.pac", Eski11 = "http://127.0.0.1:8881/proxy.pac";
    const int Kapali = 9, Acik = 13; // 4 biti: PAC kullanımı
    static string Dosya => Path.Combine(Kayit.Klasor, "eski-proxy.txt");
    static int kalan;

    // Süreç öldürülünce bellekteki durum gider, Windows ayarı ve dosya kalır.
    static void ZorlaKapat() => typeof(SistemProxy).GetField("bizim", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
    static void Onayla(string url) => Bekle(SistemProxy.Ayarla(url, () => true), "onay işlenmedi");
    static void AcKapat(string url) { Onayla(url); SistemProxy.GeriAl(); }

    static void Senaryo(string ad, int bayrak, string? adres, Action adimlar, int sonBayrak, string? sonAdres, bool dosyaKalir = false)
    {
        Kayit.Klasor = Directory.CreateTempSubdirectory("altigecit-test-").FullName;
        ZorlaKapat();
        (WinInet.Bayrak, WinInet.Adres, WinInet.YazarkenOl) = (bayrak, adres, false);
        string hata = "";
        try { adimlar(); } catch (Exception e) { hata = $" {e.GetType().Name}: {e.Message}"; }
        bool ok = hata == "" && WinInet.Bayrak == sonBayrak && WinInet.Adres == sonAdres && File.Exists(Dosya) == dosyaKalir;
        if (!ok) kalan++;
        Console.WriteLine($"{(ok ? "GEÇTİ " : "KALDI ")} proxy ayarı: {ad}{(ok ? "" : $" -> {WinInet.Bayrak} [{WinInet.Adres}] dosya={File.Exists(Dosya)}{hata}")}");
        if (Directory.Exists(Kayit.Klasor)) Directory.Delete(Kayit.Klasor, recursive: true);
    }

    static void Bekle(bool kosul, string ne) { if (!kosul) throw new Exception(ne); }

    // Üretim kodundan bağımsız olarak gerçek Windows DPAPI ile aç.
    static byte[] YedegiAc(string dosya, string baslik = "v3:")
    {
        string metin = File.ReadAllText(dosya);
        Bekle(metin.StartsWith(baslik, StringComparison.Ordinal), "korumalı başlık yok");
        return ProtectedData.Unprotect(Convert.FromBase64String(metin[baslik.Length..]), null, DataProtectionScope.CurrentUser);
    }

    static void Durmali(Action islem)
    {
        byte[] once = File.ReadAllBytes(Dosya);
        try { islem(); }
        catch (IOException)
        {
            Bekle(File.ReadAllBytes(Dosya).SequenceEqual(once), "asıl dosya değişti");
            return;
        }
        throw new Exception("işlem durmadı");
    }

    // 1.7.7: tek tek durumlar yerine kural. Lite'ın açılıp kapanması, çökmesi, Windows hataları, başka bir programın değişikliği ve
    // kaldırma her sırayla üç adım boyunca denenir. Sonunda Lite bir kez olağan açılıp kapanınca Windows'taki ayar, kullanıcının
    // (ya da başka programın) son istediği olmalı; Lite'ın adresi ve kurtarma dosyası kalmamalı.
    static void Kurallar(int parca)
    {
        string[] isler = ["aç", "aç-okuma hatası", "aç-yazma hatası", "açarken ölür", "izin verilmez", "kapat", "kapat-okuma hatası", "kapat-yazma hatası", "çöker",
            "başkası PAC koyar", "başkası siler", "kaldır", "kaldır-okuma hatası", "kaldır-yazma hatası"];
        var ihlaller = new List<string>();
        int sira = 0;
        var (ad0, ilk) = new (string, (int Bayrak, string? Adres))[] { ("ayar yokken", (Kapali, null)), ("PAC açıkken", (Acik, Okul)), ("PAC kapalıyken", (Kapali, Okul)) }[parca];
        for (int n = 0; n < isler.Length * isler.Length * isler.Length; n++)
            if (Dene([n / isler.Length / isler.Length, n / isler.Length % isler.Length, n % isler.Length])) sira++; // değilse olamayacak sıra (ör. açık değilken kapatmak)
        bool ok = ihlaller.Count == 0 && sira > 500;
        if (!ok) kalan++;
        Console.WriteLine($"{(ok ? "GEÇTİ " : "KALDI ")} proxy ayarı: kural ({ad0}): her sıradan sonra kullanıcının son ayarı geri geliyor\t{sira} sıra, {ihlaller.Count} ihlal: {string.Join(" ;; ", ihlaller.Take(12))}");

        bool Dene(int[] yol)
        {
            Kayit.Klasor = Path.Combine(Path.GetTempPath(), "altigecit-kural-" + Environment.ProcessId);
            if (Directory.Exists(Kayit.Klasor)) Directory.Delete(Kayit.Klasor, recursive: true);
            Directory.CreateDirectory(Kayit.Klasor);
            ZorlaKapat();
            (WinInet.Bayrak, WinInet.Adres, WinInet.YazarkenOl, WinInet.OkumaHatasi, WinInet.YazmaHatasi) = (ilk.Bayrak, ilk.Adres, false, false, false);
            var istenen = ilk;
            bool acik = false;
            var yapilan = new List<string>();
            void Ihlal(string ne) => ihlaller.Add($"[{ilk.Bayrak} {ilk.Adres}] {string.Join(" > ", yapilan)}: {ne} (Windows: {WinInet.Bayrak} [{WinInet.Adres}], beklenen {istenen.Bayrak} [{istenen.Adres}])");
            void Ayni(string ne) { if ((WinInet.Bayrak, WinInet.Adres) != istenen) Ihlal(ne); }
            foreach (int no in yol)
            {
                string ad = isler[no];
                if (no <= 4 == acik && no <= 8 || no >= 11 && acik) return false;
                yapilan.Add(ad);
                (WinInet.OkumaHatasi, WinInet.YazmaHatasi, WinInet.YazarkenOl) = (ad.Contains("okuma"), ad.Contains("yazma"), ad == "açarken ölür");
                try
                {
                    switch (no)
                    {
                        case <= 4: acik = SistemProxy.Ayarla(P8881, () => no != 4); break;
                        case 5 or 6 or 7:
                            bool olmali = no == 5 || no == 7 && WinInet.Adres != P8881; // başkası değiştirdiyse yazılacak bir şey yok
                            if (SistemProxy.KapanistaGeriAl() != olmali) Ihlal("kapanış sonucu yanlış");
                            acik = false;
                            break;
                        case 8: acik = false; break;
                        case 9: (WinInet.Bayrak, WinInet.Adres) = istenen = (Acik, Baska); break;
                        case 10: (WinInet.Bayrak, WinInet.Adres) = istenen = (Kapali, null); break;
                        default:
                            SistemProxy.ArtigiTemizle();
                            Kayit.KaldirmadaTemizle(); // kaldırıcı ancak hata yoksa buraya gelir
                            Ayni("kaldırma eski ayarı bırakmadı");
                            break;
                    }
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or OperationCanceledException) { if (no < 11) acik = false; }
                (WinInet.OkumaHatasi, WinInet.YazmaHatasi, WinInet.YazarkenOl) = (false, false, false);
                if (!acik) ZorlaKapat(); // süreç bitti: bellektekiler gider
                if (no == 5) Ayni("olağan kapanış eski ayarı bırakmadı");
                if (acik && no <= 4 && WinInet.Adres != P8881) Ihlal("açıldı ama Windows Lite'ı kullanmıyor");
            }
            if (!acik) Onayla(P8881);
            SistemProxy.GeriAl();
            yapilan.Add("olağan aç kapat");
            Ayni("ayar geri gelmedi");
            if (File.Exists(Dosya)) Ihlal("kurtarma dosyası kaldı");
            Directory.Delete(Kayit.Klasor, recursive: true);
            return true;
        }
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args is ["kurallar", var parca]) { Kurallar(int.Parse(parca)); return kalan == 0 ? 0 : 1; } // ayrı takımlar: aynı anda çalışır

        foreach (bool okuma in new[] { true, false })
            Senaryo($"kapanışta {(okuma ? "okuma" : "yazma")} hatası yedeği korur ve sonraki açılış kurtarır", Acik, Okul, () =>
            {
                Onayla(P8881);
                byte[] once = File.ReadAllBytes(Dosya);
                (WinInet.OkumaHatasi, WinInet.YazmaHatasi) = (okuma, !okuma);
                try
                {
                    Bekle(!SistemProxy.KapanistaGeriAl() && !SistemProxy.KapanistaGeriAl(), "hata bildirilmedi");
                    Bekle(WinInet.Adres == P8881 && once.SequenceEqual(File.ReadAllBytes(Dosya)), "yedek değişti");
                }
                finally { WinInet.OkumaHatasi = WinInet.YazmaHatasi = false; }
                ZorlaKapat();
                AcKapat(P9000);
            }, Acik, Okul);

        const string Ozel = "https://okul.test/özel.pac?hesap=deneme-1234";
        Senaryo("v3 yedeği kullanıcı DPAPI ile açılıyor ve adres diskte görünmüyor", Acik, Ozel, () =>
        {
            Onayla(P8881);
            string diskte = File.ReadAllText(Dosya);
            Bekle(!diskte.Contains("okul.test") && !diskte.Contains("deneme-1234") && !diskte.Contains(P8881), "açık adres");
            Bekle(Encoding.UTF8.GetString(YedegiAc(Dosya)) == $"v2\n{P8881}\n{Acik}\n{Ozel}", "içerik değişti");
            SistemProxy.GeriAl();
        }, Acik, Ozel);
        Senaryo("v2 yedeği korumalı biçime geçiyor ve ikinci kapanmada kurtarılıyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, $"v2\r\n{P8881}\r\n{Acik}\r\n{Ozel}\r\n");
            Onayla(P9000);
            Bekle(Encoding.UTF8.GetString(YedegiAc(Dosya)).EndsWith(Ozel, StringComparison.Ordinal), "eski adres yok");
            ZorlaKapat(); AcKapat(P8881);
        }, Acik, Ozel);
        Senaryo("kesik v3 kaydı açılışta ve kaldırmada korunuyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "v3:yarım");
            Durmali(() => Onayla(P9000));
            Durmali(SistemProxy.ArtigiTemizle);
            Bekle(Bozuklar().Length == 0, "şifreli dosya taşındı");
        }, Acik, P8881, true);
        Senaryo("DPAPI ile açılamayan kayıt eski biçime düşmüyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "v3:" + Convert.ToBase64String(Encoding.UTF8.GetBytes($"v2\n{P8881}\n{Acik}\n{Okul}")));
            Durmali(() => Onayla(P9000));
        }, Acik, P8881, true);
        Senaryo("korumalı içerik hatalıysa geri yükleme duruyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "v3:" + Convert.ToBase64String(ProtectedData.Protect("v2\nkesik"u8.ToArray(), null, DataProtectionScope.CurrentUser)));
            Durmali(SistemProxy.ArtigiTemizle);
        }, Acik, P8881, true);
        Senaryo("kilitli geçici dosyada eski v2 ve Windows ayarı korunuyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, $"v2\n{P8881}\n{Acik}\n{Ozel}");
            using var kilit = File.Open(Dosya + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None);
            Durmali(() => Onayla(P9000));
        }, Acik, P8881, true);
        Senaryo("kaldırmada PAC boşken de bozuk eski dosya korumalı saklanıyor", Kapali, null, () =>
        {
            byte[] asil = [0xff, 0x00, 0x80, 0x01, 0x25];
            File.WriteAllBytes(Dosya, asil);
            SistemProxy.ArtigiTemizle();
            var tek = Kayit.KaldirmadaTemizle().Single();
            Bekle(YedegiAc(tek, "v3-bozuk:").SequenceEqual(asil), "özgün baytlar kayıp");
        }, Kapali, null);
        Senaryo("kaldırmada başka PAC etkinken açılamayan v3 korunuyor", Acik, Baska, () =>
        {
            const string eski = "v3:kesik";
            File.WriteAllText(Dosya, eski);
            SistemProxy.ArtigiTemizle();
            var tek = Kayit.KaldirmadaTemizle().Single();
            Bekle(Encoding.UTF8.GetString(YedegiAc(tek, "v3-bozuk:")) == eski, "asıl kayıt kayboldu");
        }, Acik, Baska);
        Senaryo("yabancı PAC için onay verilmezse bozuk eski kayıt yerinde kalıyor", Acik, Baska, () =>
        {
            File.WriteAllText(Dosya, "bozuk");
            Bekle(!SistemProxy.Ayarla(P8881, () => false), "reddedilen onay yok sayıldı");
            Bekle(File.ReadAllText(Dosya) == "bozuk" && Bozuklar().Length == 0, "yedek değişti");
        }, Acik, Baska, true);
        Senaryo("boş eski dosyanın korumalı kopyası bayt kaybetmiyor", Acik, P8881, () =>
        {
            File.WriteAllBytes(Dosya, []);
            AcKapat(P8881);
            Bekle(YedegiAc(Bozuklar().Single(), "v3-bozuk:").Length == 0, "boş yedek değişti");
        }, Kapali, null);
        Senaryo("yeni bozuk yedek var olan yedeğin üzerine yazılmıyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "eski");
            var ad = SistemProxy.BozukAdi;
            SistemProxy.BozukAdi = () => SistemProxy.BozukOnEk + "1.txt";
            try
            {
                string dosya = Kayit.Yol(SistemProxy.BozukAdi());
                File.WriteAllText(dosya, "ilk");
                Durmali(() => Onayla(P9000));
                Bekle(File.ReadAllText(dosya) == "ilk" && !File.Exists(Dosya + ".tmp"), "ilk yedek değişti veya geçici dosya kaldı");
            }
            finally { SistemProxy.BozukAdi = ad; }
        }, Acik, P8881, true);

        Senaryo("başlangıçta yabancı PAC onaysız değişmiyor", Acik, Okul,
            () => Bekle(!SistemProxy.Ayarla(P8881), "onaysız başladı"), Acik, Okul);
        Senaryo("yabancı PAC reddedilince yedek de yazılmıyor", Acik, Okul,
            () => Bekle(!SistemProxy.Ayarla(P8881, () => false), "ret yok sayıldı"), Acik, Okul);
        Senaryo("onay sırasında değişen PAC korunuyor", Acik, Okul, () =>
        {
            try { SistemProxy.Ayarla(P8881, () => { WinInet.Adres = Baska; return true; }); }
            catch (IOException) { return; }
            throw new Exception("değişiklik algılanmadı");
        }, Acik, Baska);
        Senaryo("çökme kalıntısı tekrar sormadan kurtarılıyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat();
            Bekle(SistemProxy.Ayarla(P9000), "kurtarılamadı"); SistemProxy.GeriAl();
        }, Acik, Okul);
        const string klasik = "http://127.0.0.1:8881/altigecit.pac";
        Senaryo("Lite klasik PAC adresini kendi kalıntısı saymıyor", Acik, klasik,
            () => Bekle(!SistemProxy.Ayarla(SistemProxy.Adres(8881)), "izinsiz değişiklik"), Acik, klasik);
        Senaryo("Lite kaldırılırken klasik PAC korunuyor", Acik, klasik, SistemProxy.ArtigiTemizle, Acik, klasik);
        Senaryo("Lite kapanışında onaylı eski PAC geri geliyor", Acik, klasik, () => AcKapat(P8881), Acik, klasik);
        // Normal kapanış
        Senaryo("normal kapanış, önceki ayar boş", Kapali, null, () => AcKapat(P8881), Kapali, null);
        Senaryo("normal kapanış, önceki adres açık", Acik, Okul, () => AcKapat(P8881), Acik, Okul);
        Senaryo("normal kapanış, önceki adres kayıtlı ama kapalı", Kapali, Okul, () => AcKapat(P8881), Kapali, Okul);
        Senaryo("normal kapanıp farklı portla açılma", Acik, Okul, () => { AcKapat(P8881); AcKapat(P9000); }, Acik, Okul);
        Senaryo("açıkken kullanıcı değiştirdi, dokunulmadı", Kapali, null, () =>
        {
            Onayla(P8881); (WinInet.Bayrak, WinInet.Adres) = (Acik, Baska); SistemProxy.GeriAl();
        }, Acik, Baska);

        // Zorla kapanma
        Senaryo("zorla kapanma, önceki ayar boş", Kapali, null, () => { Onayla(P8881); ZorlaKapat(); AcKapat(P8881); }, Kapali, null);
        Senaryo("zorla kapanma, önceki adres açık", Acik, Okul, () => { Onayla(P8881); ZorlaKapat(); AcKapat(P8881); }, Acik, Okul);
        Senaryo("zorla kapanma, önceki adres kapalı", Kapali, Okul, () => { Onayla(P8881); ZorlaKapat(); AcKapat(P8881); }, Kapali, Okul);
        Senaryo("zorla kapanıp farklı portla açılma", Acik, Okul, () => { Onayla(P9000); ZorlaKapat(); AcKapat(P8881); }, Acik, Okul);
        Senaryo("üst üste üç zorla kapanma", Acik, Okul, () =>
        {
            foreach (string u in new[] { P8881, P9000, P8881 }) { Onayla(u); ZorlaKapat(); }
            AcKapat(P9000);
        }, Acik, Okul);
        foreach (string u in new[] { P8881, P9000 })
            Senaryo($"kurtarma sırasında yine zorla kapanma ({new Uri(u).Port})", Acik, Okul, () =>
            {
                Onayla(P8881); ZorlaKapat();
                WinInet.YazarkenOl = true; try { Onayla(u); } catch (OperationCanceledException) { }
                WinInet.YazarkenOl = false; ZorlaKapat(); AcKapat(P8881);
            }, Acik, Okul);
        Senaryo("kayıt yazıldı, ayar değişmeden zorla kapandı", Acik, Okul, () =>
        {
            WinInet.YazarkenOl = true; try { Onayla(P8881); } catch (OperationCanceledException) { }
            WinInet.YazarkenOl = false; ZorlaKapat(); AcKapat(P8881);
        }, Acik, Okul);

        // Zorla kapanmadan sonra ayar başka bir programa geçti: kayıt kullanılmamalı
        Senaryo("yeni kayıt varken başka programın /proxy.pac adresi korunuyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); (WinInet.Bayrak, WinInet.Adres) = (Acik, Baska); AcKapat(P8881);
        }, Acik, Baska);
        Senaryo("yeni kayıt varken 8881/proxy.pac da korunuyor", Kapali, null, () =>
        {
            Onayla(P8881); ZorlaKapat(); (WinInet.Bayrak, WinInet.Adres) = (Acik, Eski11); AcKapat(P8881);
        }, Acik, Eski11);
        Senaryo("yeni kayıt varken kullanıcı PAC'ı boşalttı", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); (WinInet.Bayrak, WinInet.Adres) = (Kapali, null); AcKapat(P8881);
        }, Kapali, null);
        Senaryo("eski kayıt varken başka programın /proxy.pac adresi korunuyor", Acik, Baska, () =>
        {
            File.WriteAllText(Dosya, $"{Acik}\n{Okul}"); AcKapat(P8881);
        }, Acik, Baska);

        // Kullanıcı otomatik proxy'yi kapattı ama Windows adresi tutuyor: kapalı kalmalı
        Senaryo("açıkken PAC kapatıldı, önceki açıktı: kapalı kalıyor", Acik, Okul, () =>
        {
            Onayla(P8881); WinInet.Bayrak = Kapali; SistemProxy.GeriAl();
        }, Kapali, Okul);
        Senaryo("açıkken PAC kapatıldı, önceki boştu: kapalı kalıyor", Kapali, null, () =>
        {
            Onayla(P8881); WinInet.Bayrak = Kapali; SistemProxy.GeriAl();
        }, Kapali, null);
        Senaryo("zorla kapanmadan sonra PAC kapatıldı: kapalı kalıyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); WinInet.Bayrak = Kapali; AcKapat(P8881);
        }, Kapali, Okul);
        Senaryo("PAC kapatılıp yeniden açıldı: önceki ayar geri geliyor", Acik, Okul, () =>
        {
            Onayla(P8881); WinInet.Bayrak = Kapali; WinInet.Bayrak = Acik; SistemProxy.GeriAl();
        }, Acik, Okul);

        // Kaldırırken kalan ayarın temizlenmesi
        Senaryo("kaldırırken zorla kapanmadan kalan ayar geri alınıyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); SistemProxy.ArtigiTemizle();
        }, Acik, Okul);
        Senaryo("kaldırırken başkasının ayarına dokunulmuyor", Acik, Baska, () =>
        {
            File.WriteAllText(Dosya, $"v2\n{P8881}\n{Acik}\n{Okul}"); SistemProxy.ArtigiTemizle();
        }, Acik, Baska, dosyaKalir: true);
        Senaryo("kaldırırken ayar boşsa bir şey yapılmıyor", Kapali, null, () => SistemProxy.ArtigiTemizle(), Kapali, null);

        // Eski sürümlerden geçiş
        Senaryo("1.2 - 1.2.2 zorla kapanmış, eski kayıtla kurtarma", Acik, P9000, () => { File.WriteAllText(Dosya, $"{Acik}\n{Okul}"); AcKapat(P8881); }, Acik, Okul);
        Senaryo("1.1 zorla kapanmış: sahibi belirsiz, etkin ayar korunuyor", Acik, Eski11, () => { File.WriteAllText(Dosya, $"{Acik}\n{Okul}"); AcKapat(P8881); }, Acik, Eski11);

        // Kayıt sorunları
        Senaryo("altigecit-lite.pac kalmış, kayıt yok: boşaltılıyor", Acik, P8881, () => AcKapat(P8881), Kapali, null);
        Senaryo("altigecit-lite.pac kalmış, kayıt bozuk: ölü adres boşaltılıyor, bozuk kayıt aynen saklanıyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "v2\nbozuk"); AcKapat(P8881);
            Bekle(Encoding.UTF8.GetString(YedegiAc(Bozuklar().Single(), "v3-bozuk:")) == "v2\nbozuk", "bozuk kayıt saklanmadı");
        }, Kapali, null);
        Senaryo("kayıt yazılamıyor: Windows ayarına dokunulmuyor", Acik, Okul, () =>
        {
            Directory.CreateDirectory(Dosya); // dosyanın yerinde klasör var
            bool durdu = false; try { Onayla(P8881); } catch (IOException) { durdu = true; }
            Bekle(durdu, "hata vermedi"); SistemProxy.GeriAl();
        }, Acik, Okul);
        Senaryo("yeni kayıt yazılamayınca eski kayıt bozulmuyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); string once = File.ReadAllText(Dosya);
            using (File.Open(Dosya, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool durdu = false; try { Onayla(P9000); } catch (IOException) { durdu = true; }
                Bekle(durdu, "hata vermedi");
            }
            Bekle(File.ReadAllText(Dosya) == once && WinInet.Adres == P8881, "kayıt ya da ayar değişti");
            AcKapat(P8881);
        }, Acik, Okul);

        // Yedek okunamıyorsa (1.5.0): kullanıcının eski ayarı yalnızca kayıtta, kaybolmamalı. Önceden kaldırıcı
        // bu durumda hatayı yutup yedeği siliyordu.
        Senaryo("kalıntı varken yedek okunamıyor: açılış durur, Windows ve yedek değişmez", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); string once = File.ReadAllText(Dosya);
            using (File.Open(Dosya, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                bool durdu = false; try { Onayla(P9000); } catch (IOException) { durdu = true; }
                Bekle(durdu, "hata vermedi");
                Bekle(WinInet.Adres == P8881 && WinInet.Bayrak == Acik, "Windows ayarı değişti");
            }
            Bekle(File.ReadAllText(Dosya) == once, "yedek değişti");
            AcKapat(P8881); // dosya açılınca kurtarma normal çalışıyor
        }, Acik, Okul);
        Senaryo("kaldırırken yedek okunamıyor: hata veriyor, yedek ve ayar korunuyor", Acik, Okul, () =>
        {
            Onayla(P8881); ZorlaKapat(); string once = File.ReadAllText(Dosya);
            using (File.Open(Dosya, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                bool durdu = false; try { SistemProxy.ArtigiTemizle(); } catch (IOException) { durdu = true; }
                Bekle(durdu, "hata vermedi: kaldırıcı devam edip yedeği silerdi");
            }
            Bekle(File.ReadAllText(Dosya) == once && WinInet.Adres == P8881, "yedek ya da ayar değişti");
            SistemProxy.ArtigiTemizle(); // yeniden denenince kurtarılıyor
        }, Acik, Okul);
        Senaryo("yedek okunamıyor ve yerine yazılamıyor: Windows ayarına dokunulmuyor", Kapali, Okul, () =>
        {
            File.WriteAllText(Dosya, $"v2\n{P8881}\n{Acik}\n{Baska}");
            using (File.Open(Dosya, FileMode.Open, FileAccess.Read, FileShare.Write | FileShare.Delete)) // başka program kilitlemiş gibi
            {
                bool durdu = false; try { Onayla(P8881); } catch (IOException) { durdu = true; }
                Bekle(durdu && WinInet.Adres == Okul && WinInet.Bayrak == Kapali, "hata vermedi ya da ayar değişti");
            }
            File.Delete(Dosya);
        }, Kapali, Okul);

        // Yedek biçimleri (1.5.1). 1.5.0, sonda satır sonu ya da CRLF olunca eski adresi siliyor, otomatik proxy'yi kapatıyor ve
        // yedeği de siliyordu.
        string V2(string adres, string ayrac = "\n") => string.Join(ayrac, "v2", P8881, Acik.ToString(), adres);
        foreach (var (ad, metin) in new[] { ("sonda satır sonu", V2(Okul) + "\n"), ("sonda iki satır sonu", V2(Okul) + "\n\n"),
                                            ("CRLF", V2(Okul, "\r\n")), ("CRLF ve sonda satır sonu", V2(Okul, "\r\n") + "\r\n"),
                                            ("eski iki alanlı biçim, sonda satır sonu", $"{Acik}\n{Okul}\n") })
            Senaryo($"yedek biçimi: {ad}: eski adres geri geliyor", Acik, P8881, () =>
            {
                File.WriteAllText(Dosya, metin); AcKapat(P8881);
                Bekle(Bozuklar().Length == 0, "geçerli kayıt bozuk sayıldı");
            }, Acik, Okul);
        Senaryo("yedek biçimi: gerçekten boş eski adres geçerli sayılıyor", Kapali, null, () =>
        {
            Onayla(P8881); ZorlaKapat();
            Bekle(Encoding.UTF8.GetString(YedegiAc(Dosya)).EndsWith('\n'), "boş adresli kayıt satır sonuyla bitmeli");
            AcKapat(P8881);
            Bekle(Bozuklar().Length == 0, "boş adresli kayıt bozuk sayıldı");
        }, Kapali, null);
        Senaryo("yedek biçimi: üç alanlı v2 bozuk sayılıp saklanıyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, $"v2\n{P8881}\n{Acik}"); AcKapat(P8881);
            Bekle(Bozuklar().Length == 1, "saklanmadı");
        }, Kapali, null);
        Senaryo("bozuk yedeğin kopyası alınamazsa Windows'a ve yedeğe dokunulmuyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "bozuk");
            SistemProxy.BozukAdi = () => "eski-proxy.bozuk-sabit.txt";
            Directory.CreateDirectory(Path.Combine(Kayit.Klasor, "eski-proxy.bozuk-sabit.txt")); // kopyanın yerinde klasör var
            bool durdu = false;
            try { Onayla(P8881); } catch (IOException) { durdu = true; }
            finally { SistemProxy.BozukAdi = () => $"{SistemProxy.BozukOnEk}{Guid.NewGuid():N}.txt"; }
            Bekle(durdu && File.ReadAllText(Dosya) == "bozuk", "hata vermedi ya da yedek değişti");
            Directory.Delete(Path.Combine(Kayit.Klasor, "eski-proxy.bozuk-sabit.txt"));
            File.Delete(Dosya);
        }, Acik, P8881);
        Senaryo("kaldırırken saklanan bozuk yedek silinmiyor, bilinen dosyalar siliniyor", Acik, P8881, () =>
        {
            File.WriteAllText(Dosya, "bozuk"); SistemProxy.ArtigiTemizle();
            File.WriteAllText(Path.Combine(Kayit.Klasor, "otomatik-yakalama-kapali.txt"), "1");
            var kalan = Kayit.KaldirmadaTemizle();
            Bekle(kalan.Count == 1 && Path.GetFileName(kalan[0]).StartsWith(SistemProxy.BozukOnEk) && Encoding.UTF8.GetString(YedegiAc(kalan[0], "v3-bozuk:")) == "bozuk",
                "kalan: " + string.Join(", ", kalan.Select(Path.GetFileName)));
            Bekle(!File.Exists(Path.Combine(Kayit.Klasor, "otomatik-yakalama-kapali.txt")), "bilinen dosya silinmedi");
        }, Kapali, null);
        Senaryo("kaldırırken klasör boşsa siliniyor", Kapali, null, () =>
        {
            File.WriteAllText(Path.Combine(Kayit.Klasor, "otomatik-yakalama-kapali.txt"), "1");
            Bekle(Kayit.KaldirmadaTemizle().Count == 0 && !Directory.Exists(Kayit.Klasor), "klasör kaldı");
            Directory.CreateDirectory(Kayit.Klasor);
        }, Kapali, null);
        return kalan == 0 ? 0 : 1;
    }

    static string[] Bozuklar() => Directory.GetFiles(Kayit.Klasor, SistemProxy.BozukOnEk + "*");
}
