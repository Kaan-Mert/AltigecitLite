// Gerçek Windows yetkisini önce doğrudan denetle. Ardından geçici klasördeki sahte
// istemciyle normal, yönetici ve yetkisi okunamayan süreç davranışlarını ayrı sına.

using System.Diagnostics;

static class Test
{
    static int kalan;
    static readonly List<(string Mesaj, bool Bildirim)> uyarilar = [];
    static readonly List<string> bilgiler = [];
    const int Port = 8899;
    static string kok = "", uygulama = "", baska = "";

    enum YetkiDurumu { Normal, Windows, Yonetici, Bilinmiyor }
    static YetkiDurumu yetki;

    internal static bool? SahteYetki(Microsoft.Win32.SafeHandles.SafeProcessHandle h, bool? gercek)
    {
        if (yetki == YetkiDurumu.Windows || gercek == null || kok.Length == 0) return gercek;
        var yol = Surec.Yol(h);
        if (yol == null || !yol.StartsWith(kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !Path.GetFileName(yol).Equals(Discord.ExeAdi, StringComparison.OrdinalIgnoreCase))
            return gercek;
        return yetki switch
        {
            YetkiDurumu.Normal => false,
            YetkiDurumu.Yonetici => true,
            _ => null
        };
    }

    static void Kontrol(string ad, bool sonuc, string ek = "")
    {
        if (!sonuc) kalan++;
        Console.WriteLine($"{(sonuc ? "GEÇTİ " : "KALDI ")} Discord: {ad}\t{ek}");
    }

    static Process Baslat(string klasor, string mod, bool temiz = false) // Discord'un kendi ikonundan açılması gibi: Altıgeçit'in ayarı yok
    {
        var b = new ProcessStartInfo(Path.Combine(klasor, Discord.ExeAdi)) { UseShellExecute = false };
        b.Environment["SAHTE_MOD"] = mod;
        if (temiz) { b.Environment.Remove("REQUEST_METHOD"); b.Environment.Remove("NO_PROXY"); }
        return Process.Start(b)!;
    }

    static Dictionary<string, string> Ortam(int pid)
    {
        string Bul() => Directory.GetFiles(Discord.Klasor, $"ortam-{pid}.txt", SearchOption.AllDirectories).FirstOrDefault() ?? "";
        string dosya = Bul();
        for (int i = 0; i < 50 && !File.Exists(dosya); i++) { Thread.Sleep(100); dosya = Bul(); }
        Thread.Sleep(100);
        return File.ReadAllLines(dosya).Select(s => s.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
    }

    static List<Process> Sahteler() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Discord.ExeAdi))
        .Where(p => { try { return p.MainModule?.FileName?.StartsWith(kok, StringComparison.OrdinalIgnoreCase) == true; } catch { return false; } })
        .ToList();

    static void HepsiniKapat()
    {
        foreach (var p in Sahteler()) { try { p.Kill(); p.WaitForExit(5000); } catch (InvalidOperationException) { } }
    }

    static bool Calisiyor(int pid) { try { return !Process.GetProcessById(pid).HasExited; } catch (ArgumentException) { return false; } }

    static async Task<bool> Bekle(Func<bool> kosul, double sn)
    {
        var s = Stopwatch.StartNew();
        while (!kosul()) { if (s.Elapsed.TotalSeconds > sn) return false; await Task.Delay(100); }
        return true;
    }

    static List<(string Mesaj, bool Bildirim)> Takip()
    {
        lock (uyarilar) uyarilar.Clear();
        Discord.Takip(Port);
        lock (uyarilar) return [.. uyarilar];
    }

    static string Calisan() => string.Join(",", Discord.Listele().Select(x => Path.GetFileName(Path.GetDirectoryName(x.Yol))).Distinct().Order());

    static async Task<string?> Hata(Func<Task> is_)
    {
        try { await is_(); return null; } catch (InvalidOperationException e) { return e.Message; }
    }

    // 1.5.1: Phoenix, otomatik yolda yalnızca karar anındaki süreçler, güncelleme sürerken dokunmama, güncelleme başlatıcısı,
    // paylaşılan özette yol olmaması, kurulumun hazır sinyali ve kaldırmada yalnızca bilinen dosyalar.
    static async Task YeniTestler()
    {
        int port = Port;

        // 9) İlgisiz süreç varsa bütün grubu koru.
        HepsiniKapat();
        await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
        var ebeveyn = Baslat(uygulama, "cocuk");
        await Task.Delay(800);
        var anlik = Discord.Listele().Where(x => x.Pid == ebeveyn.Id).ToList(); // çocuğu doğmadan önceki an gibi
        var cocuk = Discord.Listele().Single(x => x.Ust == ebeveyn.Id);
        var yabanci = Baslat(uygulama, "kal");
        await Task.Delay(500);
        string? h = await Hata(() => Discord.YenidenBaslat(port, yalnizBunlar: anlik));
        Kontrol("grup değiştiğinde ebeveyn ve çocuğu da açık kaldı", Calisiyor(ebeveyn.Id) && Calisiyor(cocuk.Pid));
        Kontrol("otomatik yolda sonradan açılan ilgisiz Discord'a dokunulmadı, iş durdu", Calisiyor(yabanci.Id) && h?.Contains("yeni bir Discord") == true, h ?? "");

        // 10) Phoenix
        string phoenix = Path.Combine(Discord.Klasor, "phoenix-2.0.5");
        Directory.CreateDirectory(phoenix);
        foreach (string d in Directory.GetFiles(Path.Combine(kok, "Baska"), "SahteDiscord*")) File.Copy(d, Path.Combine(phoenix, Path.GetFileName(d)));
        string baslatici = Path.Combine(Discord.Klasor, "updater_launcher.log");
        async Task Elle(string ad, string? calisanKlasor, string beklenen)
        {
            HepsiniKapat();
            if (calisanKlasor != null) { Baslat(calisanKlasor, "kal"); await Task.Delay(600); }
            string? hata = await Hata(() => Discord.YenidenBaslat(port));
            await Task.Delay(500);
            string c = Calisan();
            Kontrol($"Phoenix, elle: {ad}", beklenen == "belirsiz" ? hata?.Contains("belli değil") == true && c == (calisanKlasor == null ? "" : c) : c == beklenen,
                $"(çalışan: [{c}] {hata})");
        }
        async Task Otomatik(string ad, string calisanKlasor, string beklenen)
        {
            HepsiniKapat();
            await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
            var ikon = Baslat(calisanKlasor, "kal");
            await Task.Delay(400);
            Discord.Izle(port);
            bool oldu = await Bekle(() => !Discord.Mesgul && !Calisiyor(ikon.Id) && Discord.Listele().Count == 1, 10);
            Kontrol($"Phoenix, otomatik: {ad}", oldu && Calisan() == beklenen, $"(çalışan: [{Calisan()}])");
        }
        await Elle("ikisi kurulu, hiçbiri çalışmıyor, başlatıcı kaydı yok: belirsiz, hiçbir şey açılmıyor", null, "belirsiz");
        File.WriteAllText(baslatici, $"selected {Discord.Klasor}\\app-9.9.9 from install-state: install-state newer\nselected {phoenix} from install-state: install-state newer\n");
        await Elle("ikisi kurulu, hiçbiri çalışmıyor, başlatıcının son seçimi Phoenix: Phoenix açılıyor", null, "phoenix-2.0.5");
        File.Delete(baslatici);
        await Elle("ikisi kurulu, klasik çalışıyor: klasik korunuyor", uygulama, "app-9.9.9");
        await Elle("ikisi kurulu, Phoenix çalışıyor: Phoenix korunuyor", phoenix, "phoenix-2.0.5");
        await Otomatik("ikisi kurulu, klasik çalışıyor: klasik korunuyor", uygulama, "app-9.9.9");
        await Otomatik("ikisi kurulu, Phoenix çalışıyor: Phoenix korunuyor", phoenix, "phoenix-2.0.5");
        HepsiniKapat();
        var a1 = Baslat(uygulama, "kal"); var a2 = Baslat(phoenix, "kal");
        await Task.Delay(600);
        string? iki = await Hata(() => Discord.YenidenBaslat(port));
        Kontrol("Phoenix: iki yapı aynı anda çalışıyorsa belirsiz, ikisine de dokunulmuyor", Calisiyor(a1.Id) && Calisiyor(a2.Id) && iki?.Contains("aynı anda") == true, iki ?? "");
        HepsiniKapat();
        string gizli = Path.Combine(kok, "gizli-klasik");
        Directory.Move(uygulama, gizli);
        await Elle("yalnız Phoenix kurulu, çalışmıyor: Phoenix açılıyor", null, "phoenix-2.0.5");
        HepsiniKapat();
        Directory.Move(gizli, uygulama);

        // 11) Güncelleme sürerken Discord'a dokunulmuyor; eski bir iz kilit oluşturmuyor.
        HepsiniKapat();
        await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
        string hazirlik = Path.Combine(Discord.Klasor, "__discord_updater_host_install_staging");
        var guncellenen = Baslat(uygulama, "kal");
        await Task.Delay(400);
        Directory.CreateDirectory(hazirlik); // çalışan Discord açıldıktan sonra: kurulumu yapan o
        Discord.Izle(port);
        await Task.Delay(1500);
        string? gh = await Hata(() => Discord.YenidenBaslat(port));
        Kontrol("güncelleme sürerken otomatik de elle de kapatılmıyor", Calisiyor(guncellenen.Id) && gh?.Contains("güncelleniyor") == true, gh ?? "");
        Directory.SetLastWriteTime(hazirlik, DateTime.Now.AddHours(-1));
        Kontrol("eski güncelleme izi kilit oluşturmuyor", Discord.GuncellemeSuruyor() == null);
        Directory.Delete(hazirlik);
        string an = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz");
        File.WriteAllLines(DiscordKaydi.GuncelleyiciYolu, [$"[{an}] INFO [updater]: Logging initialized",
            $"[{an}] INFO [updater_client::install]: Host to be installed: HostTaskIdentifier {{ version: HostVersionIdentifier {{ host: HostIdentifier {{ name: APP, release_channel: STABLE }} }} }}"]);
        Kontrol("güncelleyici kaydında kurulum sürüyorsa güncelleme sürüyor sayılıyor", Discord.GuncellemeSuruyor()?.Contains("kuruluyor") == true);
        File.AppendAllLines(DiscordKaydi.GuncelleyiciYolu, [$"[{an}] INFO [updater_client::install]: Update to latest complete."]);
        Kontrol("kurulum bitince güncelleme sürüyor sayılmıyor", Discord.GuncellemeSuruyor() == null);
        File.Delete(DiscordKaydi.GuncelleyiciYolu);

        // 12) Discord'un güncelleme başlatıcısı hiçbir zaman kapatılmıyor.
        HepsiniKapat();
        string bootstrap = Path.Combine(Discord.Klasor, "updater_bootstrap.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), bootstrap);
        using (var bs = Process.Start(new ProcessStartInfo(bootstrap, "/d /c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            Baslat(uygulama, "kal");
            await Task.Delay(500);
            await Hata(() => Discord.YenidenBaslat(port));
            Kontrol("Discord'un güncelleme başlatıcısına (updater_bootstrap.exe) dokunulmadı", !bs.HasExited);
            bs.Kill(entireProcessTree: true);
        }
        HepsiniKapat();

        // 13) Paylaşılan tanılama özetinde klasör yolu yok (önceden özel klasör adı kopyalanan metinde kalıyordu).
        string ozel = Path.Combine(kok, "Ayşe Yılmaz Özel Klasör");
        Directory.CreateDirectory(ozel);
        foreach (string d in Directory.GetFiles(Path.Combine(kok, "Baska"), "SahteDiscord*")) File.Copy(d, Path.Combine(ozel, Path.GetFileName(d)));
        var disari = Baslat(ozel, "kal");
        await Task.Delay(600);
        string ozet = string.Join("\n", Discord.TaniSatirlari(port, true, paylasim: true).Select(x => $"{x.Ad} {x.Deger}"));
        string ayrintili = string.Join("\n", Discord.TaniSatirlari(port, true, paylasim: false).Select(x => $"{x.Ad} {x.Deger}"));
        Kontrol("paylaşılan özette Discord klasörü dışındaki sürecin yolu ve PID'i yok", !ozet.Contains("Ayşe") && !ozet.Contains(kok) && !ozet.Contains($"PID {disari.Id}")
            && ayrintili.Contains("Ayşe"), ozet.Replace("\n", " | "));
        HepsiniKapat();

        // 14) Kurulum: hazır sinyali her denemeye özel; yeni sürümün nasıl bittiği doğru ayırt ediliyor.
        GuvenliDosya.HazirSonucu Dene(string mod, TimeSpan sure)
        {
            var (olay, ad) = GuvenliDosya.HazirOlayi();
            using (olay)
            {
                var b = new ProcessStartInfo(Path.Combine(kok, "Baska", Discord.ExeAdi)) { UseShellExecute = false };
                b.Environment["SAHTE_MOD"] = mod; b.Environment["SAHTE_OLAY"] = ad;
                using var p = Process.Start(b)!;
                using var soru = new Semaphore(0, int.MaxValue);
                using var yanit = new Semaphore(0, int.MaxValue);
                var s = GuvenliDosya.HazirBekle(p, olay, sure, soru, yanit);
                if (!p.HasExited) p.Kill();
                return s;
            }
        }
        Kontrol("kurulum: yeni sürüm hazır sinyali verdi", Dene("hazir", TimeSpan.FromSeconds(10)) == GuvenliDosya.HazirSonucu.Hazir);
        Kontrol("kurulum: yeni sürüm 'başlatılamadı' koduyla kapandı: geri dönülmez", Dene("cik2", TimeSpan.FromSeconds(10)) == GuvenliDosya.HazirSonucu.Baslatilamadi);
        Kontrol("kurulum: yeni sürüm 'zaten açık' koduyla kapandı: ayrı sonuç, geri dönülmez", Dene("cik3", TimeSpan.FromSeconds(10)) == GuvenliDosya.HazirSonucu.ZatenAcik);
        Kontrol("kurulum: yeni sürüm sinyalsiz çöktü: geri dönülür", Dene("erken", TimeSpan.FromSeconds(10)) == GuvenliDosya.HazirSonucu.Coktu);
        Kontrol("kurulum: süre doldu ama yeni sürüm çalışıyor: gecikti (geri dönülmez)", Dene("kal", TimeSpan.FromSeconds(2)) == GuvenliDosya.HazirSonucu.Gecikti);
        string sabitAd = GuvenliDosya.HazirOnEk + new string('a', 32);
        using (var eski = new EventWaitHandle(true, EventResetMode.ManualReset, sabitAd)) // önceki bir başlatmanın işaretli bıraktığı sinyal
        {
            var (o1, ad1) = GuvenliDosya.HazirOlayi(); var (o2, ad2) = GuvenliDosya.HazirOlayi();
            Kontrol("kurulum: her deneme yeni bir sinyal adı alıyor, eski sinyal yeni denemeyi etkilemiyor",
                ad1 != ad2 && ad1 != sabitAd && !o1.WaitOne(0) && !o2.WaitOne(0));
            o1.Dispose(); o2.Dispose();
        }
        Kontrol("kurulum: yalnızca beklenen biçimdeki sinyal adı kabul ediliyor", GuvenliDosya.HazirAdiGecerli(sabitAd)
            && !GuvenliDosya.HazirAdiGecerli(@"Local\\baska") && !GuvenliDosya.HazirAdiGecerli(sabitAd + "x"));

        // 15) Kaldırma: yalnızca bilinen uygulama dosyaları siliniyor; kilitli dosya bırakılınca yeniden deneniyor.
        string prog = Path.Combine(kok, "Programs", "AltigecitLite");
        Directory.CreateDirectory(prog);
        foreach (string ad in GuvenliDosya.UygulamaDosyalari) File.WriteAllText(Path.Combine(prog, ad), "x");
        File.WriteAllText(Path.Combine(prog, "kullanicinin-notu.txt"), "dokunma");
        var sil = GuvenliDosya.UygulamaDosyalariniSil(prog, TimeSpan.FromSeconds(1));
        Kontrol("kaldırma: bilinen dosyalar silindi, başka dosya ve klasör korundu", sil.Silinemeyen.Count == 0 && sil.Korunan.Count == 1 && sil.ExeYok
            && File.Exists(Path.Combine(prog, "kullanicinin-notu.txt")) && GuvenliDosya.UygulamaDosyalari.All(a => !File.Exists(Path.Combine(prog, a))));
        File.Delete(Path.Combine(prog, "kullanicinin-notu.txt"));
        File.WriteAllText(Path.Combine(prog, "AltigecitLite.exe"), "x");
        var kilit = File.Open(Path.Combine(prog, "AltigecitLite.exe"), FileMode.Open, FileAccess.Read, FileShare.None);
        sil = GuvenliDosya.UygulamaDosyalariniSil(prog, TimeSpan.FromSeconds(1));
        Kontrol("kaldırma: kilitli dosya silinemedi diye bildiriliyor", sil.Silinemeyen.Count == 1 && !sil.ExeYok && Directory.Exists(prog));
        _ = Task.Run(async () => { await Task.Delay(1200); kilit.Dispose(); });
        sil = GuvenliDosya.UygulamaDosyalariniSil(prog, TimeSpan.FromSeconds(6));
        Kontrol("kaldırma: kilit kalkınca yeniden denenip siliniyor, boş klasör kaldırılıyor", sil.Silinemeyen.Count == 0 && sil.Korunan.Count == 0 && !Directory.Exists(prog));
        Directory.CreateDirectory(prog);
        foreach (string ad in GuvenliDosya.UygulamaDosyalari) File.WriteAllText(Path.Combine(prog, ad), "x");
        using (File.Open(Path.Combine(prog, "siteler-lite.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            sil = GuvenliDosya.UygulamaDosyalariniSil(prog, TimeSpan.Zero);
        Kontrol("kaldırma (1.5.2): yan dosya kilitliyse EXE silinmiyor (Windows'un kaldırma komutu ona bağlı), bekleyen EXE 'korunan' sayılmıyor",
            !sil.ExeYok && File.Exists(Path.Combine(prog, "AltigecitLite.exe")) && sil.Silinemeyen.Count == 1 && sil.Korunan.Count == 0);
        Directory.Delete(prog, recursive: true);

        // 16) Güncelleme: EXE değiştirilirken hiçbir an eksik değil (1.5.0'da iki taşıma arasında kısa bir boşluk vardı).
        string exe = Path.Combine(kok, "atomik", "AltigecitLite.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllBytes(exe, new byte[200_000]);
        bool eksikGoruldu = false, dur = false;
        var izleyici = Task.Run(() => { while (!Volatile.Read(ref dur)) if (!File.Exists(exe)) eksikGoruldu = true; });
        for (int i = 0; i < 30; i++) GuvenliDosya.Degistir(exe, [.. new byte[200_000 + i]]);
        Volatile.Write(ref dur, true); await izleyici;
        Kontrol("güncelleme: EXE 30 değiştirmede hiçbir an eksik görülmedi", !eksikGoruldu && new FileInfo(exe).Length == 200_029);
    }

    // 1.5.2: 1.5.1 incelemesindeki bulgular (gerçek süreçlerle).
    static async Task YeniTestler152()
    {
        int port = Port;
        string Satirlar(bool paylasim) => string.Join("\n", Discord.TaniSatirlari(port, true, paylasim).Select(x => $"{x.Ad} {x.Deger}"));
        void Kopyala(string hedef, string? exeAdi = null)
        {
            Directory.CreateDirectory(hedef);
            foreach (string d in Directory.GetFiles(baska, "SahteDiscord*")) File.Copy(d, Path.Combine(hedef, Path.GetFileName(d)), overwrite: true);
            if (exeAdi != null) File.Copy(Path.Combine(baska, Discord.ExeAdi), Path.Combine(hedef, exeAdi), overwrite: true);
        }

        Kopyala(Path.Combine(Discord.Klasor, "phoenix-2.0.5")); // bölüm tek başına da çalışsın

        // a) Deneme kopyası (--sistemsiz) Discord'a hiç dokunmaz (önceden Discord zamanlayıcısı çalışıyordu).
        HepsiniKapat();
        await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
        Discord.Etkin = false;
        try
        {
            var yeni = Baslat(uygulama, "kal");
            await Task.Delay(400);
            Discord.Izle(port);
            await Task.Delay(1500);
            string? h = await Hata(() => Discord.YenidenBaslat(port));
            Kontrol("deneme kopyası: yeni açılan Discord yakalanmıyor, elle de kapatılmıyor",
                Calisiyor(yeni.Id) && !Discord.Mesgul && h?.Contains("deneme kopyası") == true && Satirlar(true).Contains("kapalı (deneme kopyası)"), h ?? "");
        }
        finally { Discord.Etkin = true; }
        HepsiniKapat();

        // b) Sürüm biçiminde olmayan klasör hedef seçilmiyor, hiçbir süreç kapatılmıyor.
        string asil = Discord.Klasor;
        Discord.Klasor = Path.Combine(kok, "Discord-ozel");
        string ozelAd = Path.Combine(Discord.Klasor, "app-ozel-ad");
        Kopyala(ozelAd);
        var ozelSurec = Baslat(ozelAd, "kal");
        await Task.Delay(600);
        string? oh = await Hata(() => Discord.YenidenBaslat(port));
        Kontrol("sürüm klasörü: yalnız app-ozel-ad varken hedef belirsiz, oradaki sürece dokunulmuyor",
            Discord.HedefSec(Discord.Listele()).Exe == null && Calisiyor(ozelSurec.Id) && oh != null, oh ?? "");
        string ozelOzet = Satirlar(true);
        Kontrol("sürüm klasörü: paylaşılan özette tanınmayan klasörün adı yok", !ozelOzet.Contains("app-ozel-ad") && ozelOzet.Contains("1 tanınmayan klasör")
            && Satirlar(false).Contains("app-ozel-ad"), ozelOzet.Replace("\n", " | "));
        HepsiniKapat();
        Discord.Klasor = asil;

        // c) Başlatıcı günlüğünün yaşı: eskiyse seçim kullanılmıyor; klasörü silinmiş seçim aynı yapının en yenisine gidiyor.
        string baslatici = Path.Combine(Discord.Klasor, "updater_launcher.log");
        void Gunluk(string klasor, int gun)
        {
            File.WriteAllText(baslatici, $"selected {Discord.Klasor}\\{klasor} from install-state: install-state newer\n");
            File.SetLastWriteTime(baslatici, DateTime.Now.AddDays(-gun));
        }
        Gunluk("phoenix-2.0.5", 90);
        var h90 = Discord.HedefSec([]);
        Kontrol("başlatıcı: 90 günlük günlükteki seçim kullanılmıyor (iki yapı kurulu, Discord kapalı: belirsiz)",
            h90.Exe == null && Satirlar(true).Contains("kullanılmıyor"), h90.Aciklama);
        Gunluk("phoenix-2.0.1", 1);
        var hp = Discord.HedefSec([]);
        Kontrol("başlatıcı: dünkü seçimin klasörü silinmişse aynı yapının en yenisi (phoenix-2.0.5)",
            hp.Exe != null && Path.GetFileName(Path.GetDirectoryName(hp.Exe)) == "phoenix-2.0.5" && hp.Aciklama.Contains("başlatıcı günlüğü dün değişti"), hp.Aciklama);
        Gunluk("app-1.0.1", 1);
        Kontrol("başlatıcı: dünkü seçim klasikse klasiğin en yenisi", Path.GetFileName(Path.GetDirectoryName(Discord.HedefSec([]).Exe)) == "app-9.9.9");
        Gunluk("app-Ayse-Ozel", 0);
        string sec = Satirlar(true);
        Kontrol("başlatıcı: sürüm biçiminde olmayan seçim kullanılmıyor ve paylaşımda adı yazılmıyor",
            Discord.HedefSec([]).Exe == null && !sec.Contains("Ayse") && sec.Contains("tanınmayan klasör"), sec.Replace("\n", " | "));
        File.Delete(baslatici);

        // d) Bağlantıyı açan programın adı, gerçek süreçlerle.
        using var dinleyici = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        dinleyici.Start();
        int dport = ((System.Net.IPEndPoint)dinleyici.LocalEndpoint).Port;
        string disaridaki = Path.Combine(kok, "Indirilenler");
        Kopyala(disaridaki, "DiscordYardimci-Ozel.exe");
        Kopyala(Discord.Klasor, "Ozel-Arac.exe");
        async Task<Istatistik.KaynakBilgisi> Kaynak(string exe, string? arg = null)
        {
            var b = new ProcessStartInfo(exe) { UseShellExecute = false };
            if (arg != null) b.ArgumentList.Add(arg);
            b.Environment["SAHTE_MOD"] = "baglan";
            b.Environment["SAHTE_PORT"] = dport.ToString();
            var p = Process.Start(b)!;
            using var s = await dinleyici.AcceptSocketAsync().WaitAsync(TimeSpan.FromSeconds(15));
            var k = Istatistik.Kaynak(s);
            p.Kill();
            p.WaitForExit(5000);
            return k;
        }
        var ana = await Kaynak(Path.Combine(uygulama, Discord.ExeAdi));
        var tur = await Kaynak(Path.Combine(uygulama, Discord.ExeAdi), "--type=ozel-tur");
        var arac = await Kaynak(Path.Combine(Discord.Klasor, "Ozel-Arac.exe"));
        var yabanci = await Kaynak(Path.Combine(disaridaki, "DiscordYardimci-Ozel.exe"));
        Kontrol("program adı: Discord ana süreci paylaşımda da adıyla", ana is { Ad: "Discord ana süreç", Paylasim: "Discord ana süreç" } && ana.Pid > 0, ana.ToString());
        Kontrol("program adı: bilinmeyen süreç türü paylaşımda 'Discord yardımcı süreci'", tur is { Ad: "Discord ozel-tur süreci", Paylasim: "Discord yardımcı süreci" }, $"{tur.Ad} / {tur.Paylasim}");
        Kontrol("program adı: Discord klasöründe tanınmayan program paylaşımda genel adla", arac is { Ad: "Discord Ozel-Arac", Paylasim: "Discord klasöründe başka bir program" }, $"{arac.Ad} / {arac.Paylasim}");
        Kontrol("program adı: Discord klasörü dışında 'Discord' ile başlayan program paylaşımda 'başka bir program'",
            yabanci is { Ad: "DiscordYardimci-Ozel.exe", Paylasim: "başka bir program" }, $"{yabanci.Ad} / {yabanci.Paylasim}");

        // e) Raporun tamamı (Tani.Rapor, panoya kopyalanan metin): kişisel ya da serbest metin yok.
        HepsiniKapat();
        Directory.CreateDirectory(Path.Combine(Discord.Klasor, "app-ozel-ad"));
        Gunluk("app-Ayse-Ozel", 0);
        string ayse = Path.Combine(kok, "Ayşe Yılmaz Özel Klasör 2");
        Kopyala(ayse);
        var anaSurec = Baslat(uygulama, "kal");
        await Task.Delay(300);
        var ikinciAna = Baslat(Path.Combine(Discord.Klasor, "phoenix-2.0.5"), "kal");
        var disari = Baslat(ayse, "kal");
        await Task.Delay(800);
        string an = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz");
        File.WriteAllLines(DiscordKaydi.GuncelleyiciYolu, [$"[{an}] INFO [updater]: Logging initialized",
            $"[{an}] INFO [updater_client::api]: Requesting manifest for HostIdentifier {{ name: APP, release_channel: STABLE }}",
            $"[{an}] ERROR [updater_client]: Failed 3: Other(Reqwest(reqwest::Error {{ kind: Request, url: \"https://updates.discord.com/distributions/app/manifests/latest?install_id=gizli-kimlik\", source: Os {{ code: 1, kind: DenemeOzelAd }} }}))"]);
        foreach (var (host, k) in new[] { ("ozel-test.discord.com", ana), ("okul-ozel.test", ana), ("discord.com", yabanci), ("discord.com", arac), (Discord.GuncellemeAdresi, tur) })
            Istatistik.Kaydet(Istatistik.Al(host, k), s => s.Baglanti++);
        string rapor = Tani.Rapor(port, true, null, paylasim: true), yerel = Tani.Rapor(port, true, null, paylasim: false);
        string[] gizliler = ["app-ozel-ad", "Ayse", "Ayşe", "Ozel-Arac", "ozel-tur", "DenemeOzelAd", "gizli-kimlik", "ozel-test", "okul-ozel", "DiscordYardimci",
            kok, Environment.UserName, $"PID {anaSurec.Id}", $"PID {disari.Id}"];
        var sizan = gizliler.Where(g => rapor.Contains(g, StringComparison.OrdinalIgnoreCase)).ToList();
        Kontrol("rapor: panoya kopyalanan raporun tamamında klasör, program, alan adı, hata türü, kullanıcı adı ve PID sızmıyor",
            sizan.Count == 0 && rapor.Contains("tanımsız bir hata türü") && rapor.Contains("*.discord.com"), string.Join(", ", sizan));
        Kontrol("rapor: ayrıntılı (yalnızca bu bilgisayar) görünümde aynı bilgiler duruyor",
            yerel.Contains("app-ozel-ad") && yerel.Contains("DenemeOzelAd") && yerel.Contains("ozel-test.discord.com") && yerel.Contains("Ayşe"));
        var sonucSatirlari = yerel.Split('\n').Where(s => s.Contains("Güncelleme sonucu")).ToList();
        Kontrol("rapor: iki asıl Discord aynı günlük oturumuna uyunca önce açılanın sonucu 'belirsiz' (geçmiş sonuç ayrıca), sonra açılan Phoenix'e " +
            "kayıtta kendi yapısının satırı olmadığı için kesin sonuç yazılmıyor",
            sonucSatirlari.Count == 2 && sonucSatirlari.Count(s => s.Contains("belirsiz: güncelleyici kaydı") && s.Contains("(önceki:")) == 1
            && sonucSatirlari.Count(s => s.TrimEnd().EndsWith("bilinmiyor")) == 1, string.Join(" | ", sonucSatirlari)); // sıra PID'e göre olabilir
        HepsiniKapat();
        File.Delete(baslatici);
        File.Delete(DiscordKaydi.GuncelleyiciYolu);
    }

    // 1.5.3: Discord kendini güncelleyip yeniden açılınca yakalanmıyordu (21.12.2026'da gerçek Discord'da görüldü).
    static async Task YeniTestler153(bool ilkYari, bool ikinciYari)
    {
        int port = Port;
        string An(DateTime t) => new DateTimeOffset(t).ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz", System.Globalization.CultureInfo.InvariantCulture);
        string Bas(DateTime t) => $"[{An(t)}] INFO [updater]: Logging initialized";
        string Istek(DateTime t, string ad) => $"[{An(t)}] INFO [updater_client::api]: Requesting manifest for HostIdentifier {{ name: {ad}, release_channel: STABLE }}";
        string Kur(DateTime t, string ad) => $"[{An(t)}] INFO [updater_client::install]: Host to be installed: HostTaskIdentifier {{ version: HostVersionIdentifier {{ host: HostIdentifier {{ name: {ad} }} }} }}";
        string Bitti(DateTime t) => $"[{An(t)}] INFO [updater_client::install]: Update to latest complete.";
        string kayit = DiscordKaydi.GuncelleyiciYolu;
        async Task Hazirla()
        {
            HepsiniKapat();
            File.Delete(kayit);
            await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
        }
        Task<bool> Yakalandi(int pid) => Bekle(() => !Discord.Mesgul && !Calisiyor(pid) && Discord.Listele().Count == 1, 10);

        if (ilkYari)
        {
            // a) Gerçek kayıttaki sıra: eski Discord Phoenix'i kurarken kapandı ("complete" hiç yazılmadı), yenisi ~2 dk sonra açıldı.
            await Hazirla();
            var g = DateTime.Now.AddSeconds(-150);
            File.WriteAllLines(kayit, [Bas(g), Istek(g, "APP"), Kur(g.AddSeconds(1), "APP"), Bitti(g.AddSeconds(5)), Istek(g.AddSeconds(5), "PHOENIX"), Kur(g.AddSeconds(7), "PHOENIX")]);
            var yeni = Baslat(uygulama, "kal");
            await Task.Delay(400);
            Discord.Izle(port);
            Kontrol("güncellenip yeniden açılan Discord yakalanıyor: kapanmış Discord'un yarım kurulum izi korumaya almıyor", await Yakalandi(yeni.Id));

            // b) Aynısı hazırlık klasörüyle.
            await Hazirla();
            string hazirlik = Path.Combine(Discord.Klasor, "__discord_updater_host_install_staging");
            Directory.CreateDirectory(hazirlik);
            Directory.SetLastWriteTime(hazirlik, DateTime.Now.AddMinutes(-2));
            yeni = Baslat(uygulama, "kal");
            await Task.Delay(400);
            Discord.Izle(port);
            Kontrol("güncellenip yeniden açılan Discord yakalanıyor: eski hazırlık klasörü korumaya almıyor", await Yakalandi(yeni.Id));
            Directory.Delete(hazirlik);
        }

        // Discord açılınca kurmaya başlıyor: erteleniyor. Kurulum, "yeni açılmış" sayılma süresinden sonra bitecek.
        // Senaryonun önkoşulu, ilk bakışta erteleme görülmesi. Makine takılıp Discord o âna kadar "yeni" olmaktan çıktıysa (yaşı ölçülür)
        // senaryo baştan kurulur; önkoşul sağlandığı hâlde erteleme olmazsa test kalır.
        async Task<(Process P, bool Dokunulmadi)> Ertele(string mod, bool acilis)
        {
            for (int deneme = 1; ; deneme++)
            {
                await Hazirla();
                lock (bilgiler) bilgiler.Clear();
                var p = Baslat(uygulama, mod);
                await Task.Delay(acilis ? 3500 : 500);
                var t = DateTime.Now;
                File.WriteAllLines(kayit, [Bas(t), Istek(t, "APP"), Kur(t, "APP")]);
                Discord.Izle(port, acilis);
                double yas = (DateTime.Now - p.StartTime).TotalSeconds;
                bool ertelendi;
                lock (bilgiler) ertelendi = bilgiler.Any(b => b.Contains("güncelleniyor"));
                if (!ertelendi && !acilis && yas >= Discord.YeniSinir.TotalSeconds && deneme < 4) continue;
                for (int i = 0; i < 8; i++) { await Task.Delay(500); Discord.Izle(port); }
                return (p, ertelendi && Calisiyor(p.Id) && !Discord.Mesgul);
            }
        }
        void KurulumBitti() => File.AppendAllLines(kayit, [Bitti(DateTime.Now)]);

        Process ert;
        bool dok;
        if (ilkYari)
        {
            // c) Kurulum bitince ertelenen Discord yakalanıyor.
            (ert, dok) = await Ertele("kal", false);
            KurulumBitti();
            Discord.Izle(port);
            Kontrol("ertelenen Discord kurulum bitince yakalanıyor (artık 'yeni açılmış' olmasa da)", dok && await Yakalandi(ert.Id), $"(kurulurken dokunulmadı: {dok})");

            // d) Bilgisayar açılışı: ilk bakışta güncelleniyordu. Açılış izni yalnızca ilk bakışta verilir.
            (ert, dok) = await Ertele("kal", true);
            KurulumBitti();
            Discord.Izle(port);
            Kontrol("bilgisayar açılışında güncellenen Discord da kurulum bitince yakalanıyor", dok && await Yakalandi(ert.Id), $"(kurulurken dokunulmadı: {dok})");

        }
        if (!ikinciYari) { HepsiniKapat(); File.Delete(kayit); return; }

        // e) Ertelenirken sesli görüşmeye girilmiş olabilir: dokunulmuyor, bir kez bildiriliyor.
        (ert, dok) = await Ertele("udp", false);
        KurulumBitti();
        lock (uyarilar) uyarilar.Clear();
        // Soket kalıcı: UdpSuresi boyunca beklenir, sonra bir kez uyarılır. Süre dolduktan sonra da bakmaya devam edilir.
        var bekleme = Stopwatch.StartNew();
        while (bekleme.Elapsed < Discord.UdpSuresi + TimeSpan.FromSeconds(2)) { Discord.Izle(port); await Task.Delay(400); }
        List<(string Mesaj, bool Bildirim)> u;
        lock (uyarilar) u = [.. uyarilar];
        Kontrol("ertelenen Discord'da UDP varsa (görüşme olabilir) dokunulmuyor, bir kez bildiriliyor",
            dok && Calisiyor(ert.Id) && u.Count == 1 && u[0].Bildirim && u[0].Mesaj.Contains("görüşme"), $"(ertelendi ve dokunulmadı: {dok}) " + string.Join(" | ", u.Select(x => x.Mesaj)));

        // f) Otomatik yakalama kapatılınca ya da uzun süre izlenmeyince (uyku) eski ertelemeyle Discord'a dokunulmuyor.
        foreach (string nasil in new[] { "yakalama kapatılınca", "uzun süre izlenmeyince" })
        {
            (ert, dok) = await Ertele("kal", false);
            KurulumBitti();
            if (nasil == "yakalama kapatılınca") Discord.Unut();
            else { Discord.HatirlamaOmru = TimeSpan.FromSeconds(1); await Task.Delay(1500); }
            Discord.Izle(port);
            await Task.Delay(800);
            Kontrol($"erteleme {nasil} unutuluyor", dok && Calisiyor(ert.Id) && !Discord.Mesgul);
            Discord.HatirlamaOmru = TimeSpan.FromSeconds(30);
        }

        // g) Discord kapalıyken kalan taze iz "Discord'u aç"ı engellemiyor: kapatılacak bir Discord yok.
        await Hazirla();
        string baslatici = Path.Combine(Discord.Klasor, "updater_launcher.log");
        File.WriteAllText(baslatici, $"selected {uygulama} from install-state: install-state newer\n");
        var son = DateTime.Now.AddSeconds(-30);
        File.WriteAllLines(kayit, [Bas(son), Istek(son, "PHOENIX"), Kur(son, "PHOENIX")]);
        string? hata = await Hata(() => Discord.YenidenBaslat(port));
        await Task.Delay(500);
        Kontrol("Discord kapalıyken yarım kurulum izi 'Discord'u aç'ı engellemiyor", hata == null && Discord.Listele().Count == 1, hata ?? "");
        HepsiniKapat();
        File.Delete(kayit);
        File.Delete(baslatici);
    }

    // 1.5.4: kendi ikonundan açılan Discord bazen yakalanmıyordu (23.12.2026 17:03, gerçek Discord): Altıgeçit tam başlatıcı açıkken
    // baktı, başlatıcı asıl Discord'u açıp kapandı, asıl Discord "ilgisiz" sayılıp bırakıldı.
    static async Task YeniTestler154()
    {
        int port = Port;
        foreach (string d in Directory.GetFiles(baska, "SahteDiscord*")) File.Copy(d, Path.Combine(Discord.Klasor, Path.GetFileName(d)), overwrite: true);
        string kokExe = Path.Combine(Discord.Klasor, Discord.ExeAdi), ara = Path.Combine(Discord.Klasor, "Sahte-ara.exe"), asil = Path.Combine(uygulama, Discord.ExeAdi);
        File.Copy(kokExe, ara, overwrite: true);
        File.WriteAllText(Path.Combine(Discord.Klasor, "updater_launcher.log"), $"selected {uygulama} from install-state: install-state newer\n");
        async Task<int> Ikon(string mod) // başlatıcıyı açar, listede yalnızca o varken döner
        {
            HepsiniKapat();
            await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
            var b = new ProcessStartInfo(kokExe) { UseShellExecute = false };
            b.Environment["SAHTE_MOD"] = mod; b.Environment["SAHTE_HEDEF"] = asil; b.Environment["SAHTE_ARA"] = ara;
            return Process.Start(b)!.Id;
        }
        async Task<bool> Altigecitten() => await Bekle(() => !Discord.Mesgul && Discord.Listele() is { Count: 1 } l && l[0].Aile != null, 8)
            && Ortam(Discord.Listele().Single().Pid)["ALL_PROXY"] == $"http://127.0.0.1:{Port}";

        // a) Karar anında yalnızca başlatıcı vardı; Altıgeçit kapatmaya başlayana kadar asıl Discord açıldı, başlatıcı kendi kapandı.
        foreach (string mod in new[] { "baslatici", "baslatici-ara" })
        {
            int bas = await Ikon(mod);
            await Bekle(() => Discord.Listele().Any(x => x.Pid == bas), 3);
            var anlik = Discord.Listele();
            bool acildi = await Bekle(() => !Calisiyor(bas) && Discord.Listele().Any(x => x.Aile != null), 8);
            string? h = await Hata(() => Discord.YenidenBaslat(port, yalnizBunlar: anlik));
            if (mod == "baslatici-ara")
            {
                Kontrol("ara süreçten geleni yalnızca saatine bakarak kapatmıyor", h != null && Discord.Listele().Any(x => x.Aile != null));
                Discord.Izle(port); // yeni karar, asıl sürecin kendi kimliğiyle
            }
            Kontrol($"başlatıcıdan açılan Discord yakalanıyor ({mod})",
                anlik.Count == 1 && acildi && (mod == "baslatici-ara" || h == null) && await Altigecitten(), h ?? "");
        }

        // b) Baştan sona, uygulamadaki gibi: ikona basılınca her bakışta (burada 100 ms'de bir) Izle.
        await Ikon("baslatici");
        for (int i = 0; i < 25; i++) { Discord.Izle(port); await Task.Delay(100); }
        Kontrol("ikondan açılan Discord baştan sona Altıgeçit üzerinden açılıyor", await Altigecitten());

        // c) Kapatma sırasında ilgisiz yeni bir Discord açıldıysa hemen dokunulmuyor ama unutulmuyor: bekleme süresinden sonra yakalanıyor.
        HepsiniKapat();
        await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
        var ilk = Baslat(uygulama, "kal");
        await Task.Delay(300);
        var karar = Discord.Listele();
        var sonra = Baslat(uygulama, "kal");
        await Task.Delay(300);
        await Hata(() => Discord.YenidenBaslat(port, yalnizBunlar: karar));
        bool dokunulmadi = Calisiyor(sonra.Id) && Calisiyor(ilk.Id);
        bool sonunda = await Bekle(() => { Discord.Izle(port); return !Discord.Mesgul && !Calisiyor(sonra.Id); }, 9);
        Kontrol("kapatma sırasında açılan yeni Discord bekleme süresinden sonra yakalanıyor", dokunulmadi && sonunda && await Altigecitten(), $"({dokunulmadi} {sonunda})");

        // d) Zaten kurulu modüller için yazılan istek satırı kurulum sayılmıyor ("Discord'u aç" 10 dakika engelleniyordu).
        string an = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz");
        File.WriteAllLines(DiscordKaydi.GuncelleyiciYolu, [$"[{an}] INFO [updater]: Logging initialized",
            $"[{an}] INFO [updater_client::api]: Requesting manifest for HostIdentifier {{ name: APP, release_channel: STABLE }}",
            $"[{an}] INFO [updater_client::install]: Already up to date. Nothing to do.", $"[{an}] INFO [updater_client::install]: Update to latest complete.",
            $"[{an}] INFO [updater_client::install]: Requesting installation of module discord_spellcheck."]);
        Discord.GuncellemeTazeligi = TimeSpan.FromMinutes(10);
        Kontrol("modül isteği satırı güncelleme sürüyor saydırmıyor", DiscordKaydi.SurenKurulum(DiscordKaydi.Oku()!, DateTime.Now, Discord.GuncellemeTazeligi) == null);
        HepsiniKapat();
    }

    // 1.5.4: Discord'un yakalanmadan kaldığı durumlar. Hepsi uygulamadaki gibi art arda Izle ile.
    static async Task YeniTestler154b()
    {
        int port = Port;
        string phoenix = Path.Combine(Discord.Klasor, "phoenix-2.0.5"), kokExe = Path.Combine(Discord.Klasor, Discord.ExeAdi), asil = Path.Combine(uygulama, Discord.ExeAdi);
        Directory.CreateDirectory(phoenix);
        foreach (string h in new[] { phoenix, Discord.Klasor })
            foreach (string d in Directory.GetFiles(baska, "SahteDiscord*")) File.Copy(d, Path.Combine(h, Path.GetFileName(d)), overwrite: true);
        File.Delete(Path.Combine(Discord.Klasor, "updater_launcher.log"));
        Process Baslatici(string hedef)
        {
            var b = new ProcessStartInfo(kokExe) { UseShellExecute = false };
            b.Environment["SAHTE_MOD"] = "baslatici"; b.Environment["SAHTE_HEDEF"] = hedef;
            return Process.Start(b)!;
        }
        async Task Bosalt() { HepsiniKapat(); await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500)); Discord.Unut(); }
        bool Bizden() => !Discord.Mesgul && Discord.Listele() is { Count: 1 } l && l[0].Aile != null
            && Discord.AnaSurecler(l) is [var a] && a.B?.Ortam is { } o && o.GetValueOrDefault("ALL_PROXY") == $"http://127.0.0.1:{Port}";
        Task<bool> Izleyerek(double sn) => Bekle(() => { Discord.Izle(port); return Bizden(); }, sn);

        // a) İki yapı kurulu, başlatıcı günlüğü yok: yalnızca başlatıcı görülürken hangi yapının açılacağı bilinemez. Beklenmeli.
        foreach (var (ad, hedef) in new[] { ("klasik", uygulama), ("Phoenix", phoenix) })
        {
            await Bosalt();
            var bas = Baslatici(Path.Combine(hedef, Discord.ExeAdi));
            await Bekle(() => Discord.Listele().Count == 1, 3);
            Discord.Izle(port);
            bool beklendi = !Discord.Mesgul && Calisiyor(bas.Id);
            bool oldu = await Izleyerek(8);
            Kontrol($"yalnızca başlatıcı açıkken beklenip başlatıcının açtığı yapı ({ad}) yakalanıyor", beklendi && oldu && Calisan() == Path.GetFileName(hedef), $"({beklendi} {oldu} {Calisan()})");
        }

        // b) Altıgeçit'in açtığı Discord hemen kapatılıp ikondan yeniden açılıyor: bekleme süresi bitince artık "yeni" değil.
        await Bosalt();
        Baslat(uygulama, "kal");
        bool ilkOldu = await Izleyerek(6);
        HepsiniKapat();
        await Task.Delay(300);
        var tekrar = Baslat(uygulama, "kal");
        bool yakalandi = await Izleyerek(10);
        Kontrol("Altıgeçit açtıktan hemen sonra kapatılıp yeniden açılan Discord da yakalanıyor", ilkOldu && yakalandi && !Calisiyor(tekrar.Id), $"({ilkOldu} {yakalandi})");

        // c) Bekleme süresinde yalnızca başlatıcı görüldü, sonra kapandı; asıl Discord bekleme bitince "yeni" değil.
        await Bosalt();
        Baslat(uygulama, "kal");
        ilkOldu = await Izleyerek(6);
        HepsiniKapat();
        var bas2 = Baslatici(asil);
        await Bekle(() => Discord.Listele().Any(x => x.Pid == bas2.Id), 3);
        Discord.Izle(port); // yalnızca başlatıcı hatırlandı
        await Bekle(() => !Calisiyor(bas2.Id), 5);
        await Task.Delay(Discord.YeniSinir + TimeSpan.FromMilliseconds(700)); // bu arada hiç bakılmadı
        yakalandi = await Izleyerek(8);
        Kontrol("kapanmış başlatıcıdan doğan Discord, artık 'yeni' olmasa da yakalanıyor", ilkOldu && yakalandi, $"({ilkOldu} {yakalandi})");

        // d) Discord her seferinde ayarı atıp kendini yeniden başlatırsa sonsuz döngü yok: üç denemeden sonra bir kez uyarıp bırakılıyor.
        await Bosalt();
        Discord.DonguSuresi = TimeSpan.FromMinutes(3);
        Discord.Otomatikler.Clear();
        lock (uyarilar) uyarilar.Clear();
        int kez = 0;
        for (int i = 0; i < 4; i++)
        {
            var p = Baslat(uygulama, "kal", temiz: true);
            if (await Bekle(() => { Discord.Izle(port); return !Discord.Mesgul && !Calisiyor(p.Id); }, i < 3 ? 9 : 6)) kez++;
            if (i < 3) HepsiniKapat();
        }
        int u;
        lock (uyarilar) u = uyarilar.Count(x => x.Mesaj.Contains("üç kez"));
        Kontrol("kısa sürede en fazla üç otomatik yeniden başlatma, dördüncüde uyarıp bırakılıyor", kez == 3 && u == 1, $"({kez} kez, {u} uyarı)");
        Discord.DonguSuresi = TimeSpan.Zero;

        // e) Ayarı zaten olan yeni Discord'a (ör. kendini ayarı koruyarak yeniden başlatan) dokunulmuyor.
        await Bosalt();
        var ayarli = new ProcessStartInfo(asil) { UseShellExecute = false };
        ayarli.Environment["SAHTE_MOD"] = "kal"; ayarli.Environment.Remove("REQUEST_METHOD"); ayarli.Environment["NO_PROXY"] = "localhost";
        ayarli.Environment["HTTPS_PROXY"] = ayarli.Environment["ALL_PROXY"] = $"http://127.0.0.1:{Port}";
        var ap = Process.Start(ayarli)!;
        for (int i = 0; i < 6; i++) { await Task.Delay(300); Discord.Izle(port); }
        Kontrol("Altıgeçit'in ayarını zaten almış yeni Discord'a dokunulmuyor", Calisiyor(ap.Id) && !Discord.Mesgul);
        HepsiniKapat();
    }

    static async Task YeniTestler155()
    {
        Kontrol("yardım metni yalnız güvenli hata alanlarını önerir", Discord.TaniYardimi.Contains("özeti gözden geçir")
            && Discord.TaniYardimi.Contains("sürüm, hata türü ve tekrar adımlarını")
            && !Discord.TaniYardimi.Contains("gönder"));
        int okuma = 0;
        Surec.Bellek? Oku(int pid, bool ortam) { okuma++; return new("", new()); }
        var baslangic = DateTime.Now;
        var ana = new Discord.Surecim(112, 0, Path.Combine(uygulama, Discord.ExeAdi), baslangic, false);
        var alt = ana with { Pid = 113, Ust = 112 };
        HashSet<(int, DateTime?)> bilinen = [(112, baslangic)];
        bool atlandi = true;
        for (int i = 0; i < 3; i++) atlandi &= Discord.AdaylariOku([ana, alt], bilinen, Oku).Count == 0;
        Kontrol("izleme aynı ana süreci tekrar okumaz ve alt süreci ana saymaz", atlandi && okuma == 0);
        var yeniAna = ana with { Baslama = baslangic.AddMinutes(1) };
        var yeniAday = Discord.AdaylariOku([yeniAna], bilinen, Oku);
        var tam = Discord.AdaylariOku([ana, alt], null, Oku);
        Kontrol("PID tekrarında ve tam denetimde ortam yeniden okunur", okuma == 2 && yeniAday.Count == 1 && tam.Count == 1);
        Discord.Bekleme = TimeSpan.Zero;
        Discord.YeniSinir = TimeSpan.FromSeconds(10);

        // 1.7.1: açılıştaki kısa ömürlü UDP soketi görüşme değil. Soket varken dokunulmaz, kapanınca yakalanır.
        HepsiniKapat();
        Discord.Unut();
        lock (uyarilar) uyarilar.Clear();
        using (var kisa = Baslat(uygulama, "udp-kisa", temiz: true))
        {
            bool acik = await Bekle(() => Surec.UdpVar(new HashSet<int> { kisa.Id }) == true, 5);
            bool oldu = await Bekle(() => { Discord.Izle(Port); return !Discord.Mesgul && !Calisiyor(kisa.Id) && Discord.Listele().Count == 1; }, 8);
            lock (uyarilar) Kontrol("açılıştaki kısa UDP soketi görüşme sayılmıyor, kapanınca Discord yakalanıyor", acik && oldu && uyarilar.Count == 0,
                $"({acik} {oldu}; {string.Join(" | ", uyarilar.Select(x => x.Mesaj))})");
        }

        // 1.7.1: denetim sırasında yeni bir süreç doğarsa hemen uyarma, sonraki bakışta yeniden dene. Üst üste sürerse bir kez yaz.
        HepsiniKapat();
        Discord.Unut();
        lock (uyarilar) uyarilar.Clear();
        var sayilar = new List<int>();
        bool dogur = true;
        Discord.UdpDenetimi = p => { if (dogur) { using var y = Baslat(uygulama, "kal", temiz: true); } return Surec.UdpVar(p); };
        using (var degisen = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            for (int i = 0; i < 4; i++)
            {
                Discord.Izle(Port);
                await Bekle(() => !Discord.Mesgul, 6);
                await Task.Delay(100);
                lock (uyarilar) sayilar.Add(uyarilar.Count);
            }
            bool acikKaldi = Calisiyor(degisen.Id);
            dogur = false;
            bool oldu = await Bekle(() => { Discord.Izle(Port); return !Discord.Mesgul && !Calisiyor(degisen.Id) && Discord.Listele().Count == 1; }, 8);
            Kontrol("süreçler değişince ilk denemeler sessiz, üst üste sürerse tek uyarı, durulunca yakalanıyor",
                acikKaldi && oldu && sayilar.SequenceEqual([0, 0, 1, 1]), $"({acikKaldi} {oldu} [{string.Join(",", sayilar)}])");
        }
        Discord.UdpDenetimi = Surec.UdpVar;

        // 1.7.5: Discord kapatıldıktan sonra yakalama kapatılırsa iş yarıda kalmamalı: Discord kapalı bırakılmaz.
        HepsiniKapat();
        Discord.Unut();
        using (var yarim = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var kapatan = new Thread(() => { yarim.WaitForExit(); Discord.OtomatikIzleme = false; }) { IsBackground = true, Priority = ThreadPriority.Highest };
            kapatan.Start();
            string? yarimHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
            kapatan.Join(3000);
            Discord.OtomatikIzleme = true;
            Kontrol("kapatma başladıktan sonra yakalama kapatılsa da Discord yeniden açılıyor", yarimHata == null && !Calisiyor(yarim.Id)
                && await Bekle(() => Discord.Listele().Count == 1, 3), yarimHata ?? "");
        }

        // 1.7.6: Lite kapanmak üzereyken açılan Discord'a kapanacak proxy'nin adresi verilmez, yoksa güncelleyicisi ona takılır.
        HepsiniKapat();
        Discord.Unut();
        using (var kapanis = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var kapatan = new Thread(() => { kapanis.WaitForExit(); Discord.Kapaniyor = true; }) { IsBackground = true, Priority = ThreadPriority.Highest };
            kapatan.Start();
            string? kapanisHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
            Discord.Kapaniyor = false;
            var acilan = Discord.Listele();
            Kontrol("Lite kapanırken yeniden açılan Discord proxy ayarı olmadan açılıyor", kapanisHata == null && acilan.Count == 1
                && acilan[0].Pid != kapanis.Id && Ortam(acilan[0].Pid) is { } o && o["ALL_PROXY"] == "<yok>" && o["HTTPS_PROXY"] == "<yok>", kapanisHata ?? "");
        }

        // 1.7.7: Lite kapanıyorsa ve henüz hiçbir şey kapatılmadıysa Discord'a dokunulmaz.
        HepsiniKapat();
        Discord.Unut();
        using (var dokunma = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            Discord.Kapaniyor = true;
            string? dokunmaHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
            Discord.Kapaniyor = false;
            Kontrol("Lite kapanırken henüz kapatılmamış Discord'a dokunulmuyor", dokunmaHata == null && Calisiyor(dokunma.Id), dokunmaHata ?? "");
        }

        // 1.7.7: ana Discord kapatıldıktan sonra kısa ömürlü bir süreç görünüp kendiliğinden kapanırsa Discord kapalı kalmamalı.
        int acilmayan = 0; string kisaHata = "";
        for (int tekrar = 0; tekrar < 4; tekrar++)
        {
            HepsiniKapat();
            Discord.Unut();
            using var asil = Baslat(uygulama, "kal", temiz: true);
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var doguran = new Thread(() => { asil.WaitForExit(); for (int i = 0; i < 12; i++) { Baslat(uygulama, "erken").Dispose(); Thread.Sleep(5); } }) { IsBackground = true, Priority = ThreadPriority.Highest };
            doguran.Start();
            string? h2 = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
            doguran.Join(5000);
            await Task.Delay(700);
            if (Discord.Listele().Count == 0) { acilmayan++; kisaHata = h2 ?? "hata yok"; }
        }
        Kontrol("kapatma sırasında görünüp kapanan süreç Discord'u kapalı bırakmıyor", acilmayan == 0, $"({acilmayan}/4 kapalı kaldı: {kisaHata})");

        // 1.7.6: Lite henüz hiçbir şeyi kapatmadan kullanıcı Discord'dan çıktıysa otomatik yakalama onu geri açmaz.
        HepsiniKapat();
        Discord.Unut();
        using (var cikilan = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var cikanlar = Discord.Listele();
            HepsiniKapat();
            await Bekle(() => Discord.Listele().Count == 0, 3);
            string? cikisHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: cikanlar));
            Kontrol("kullanıcının kapattığı Discord otomatik yolda geri açılmıyor", cikisHata == null && !await Bekle(() => Discord.Listele().Count > 0, 1.5), cikisHata ?? "");
        }

        // 1.7.7: aynı kural, deneme sınırı ya da süre dolduğunda da geçerli.
        HepsiniKapat();
        Discord.Unut();
        using (var cikilan = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var cikanlar = Discord.Listele();
            HepsiniKapat();
            await Bekle(() => Discord.Listele().Count == 0, 3);
            var sure = Discord.KapatmaSuresi;
            Discord.KapatmaSuresi = TimeSpan.Zero;
            string? sinirHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: cikanlar));
            Discord.KapatmaSuresi = sure;
            Kontrol("deneme sınırı dolunca da kullanıcının kapattığı Discord geri açılmıyor", sinirHata == null && !await Bekle(() => Discord.Listele().Count > 0, 1.5), sinirHata ?? "");
        }

        // 1.7.6: süresinde kapanmayan Discord'dan vazgeçiliyor. "Birazdan yeniden denenecek" denmemeli.
        HepsiniKapat();
        Discord.Unut();
        using (var kapanmayan = Baslat(uygulama, "kal", temiz: true))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            var sure = Discord.KapatmaSuresi;
            Discord.KapatmaSuresi = TimeSpan.Zero;
            string? kalanHata = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
            Discord.KapatmaSuresi = sure;
            Kontrol("kapanmayan Discord için yeniden denenecek denmiyor", Calisiyor(kapanmayan.Id) && kalanHata?.Contains("kapatılamadı") == true && !kalanHata.Contains("yeniden denenecek"), kalanHata ?? "");
        }

        // 1.7.5: bu arada kapanmış süreç "yetki yok" sayılmamalı, yoksa yanlış yönetici uyarısı verilip vazgeçiliyor.
        int kapanan;
        using (var kisa = Baslat(uygulama, "erken")) { kapanan = kisa.Id; kisa.WaitForExit(); }
        await Bekle(() => !Calisiyor(kapanan), 3);
        Kontrol("kapanmış süreç yetki sorunundan ayırt ediliyor", Surec.Ac(kapanan, Surec.SinirliSorgu, out bool yok) == null && yok);

        Discord.UdpSuresi = TimeSpan.FromMilliseconds(600);
        foreach (string yol in new[] { "yeni", "açılış", "kısa güncelleme" })
        {
            HepsiniKapat();
            Discord.Unut();
            using var a = Baslat(uygulama, "udp");
            bool udp = await Bekle(() => Surec.UdpVar(new HashSet<int> { a.Id }) == true, 5);
            lock (uyarilar) uyarilar.Clear();
            if (yol == "kısa güncelleme")
            {
                string Satir(string m) => $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.ffffff zzz}] INFO [test]: {m}";
                File.WriteAllLines(DiscordKaydi.GuncelleyiciYolu, [Satir("Logging initialized"),
                    Satir("Requesting manifest for HostIdentifier { name: APP, release_channel: STABLE }"),
                    Satir("Host to be installed: HostTaskIdentifier { name: APP }")]);
                Discord.Izle(Port);
                Kontrol("kısa kurulum gerçekten algılandı", Discord.GuncellemeSuruyor() != null && !Discord.Mesgul);
                File.AppendAllLines(DiscordKaydi.GuncelleyiciYolu, [Satir("Update to latest complete.")]);
            }
            // Kalıcı soket: süre dolana kadar beklenir, sonra bir kez uyarılıp bırakılır. Hiçbir aşamada kapatılmaz.
            for (int i = 0; i < 12; i++)
            {
                Discord.Izle(Port, yol == "açılış");
                await Bekle(() => !Discord.Mesgul, 6);
                await Task.Delay(100);
            }
            lock (uyarilar) Kontrol($"{yol} sırasında UDP açıkken korunuyor ve tek uyarı geliyor",
                udp && Calisiyor(a.Id) && Discord.Otomatikler.Count == 0 && uyarilar.Count(x => x.Mesaj.Contains("görüşme")) == 1);
        }
        HepsiniKapat();
        using (var normal = Baslat(uygulama, "kal"))
        {
            await Bekle(() => Discord.Listele().Count == 1, 4);
            Discord.UdpDenetimi = _ => null;
            Discord.Unut();
            string? u = null;
            for (int i = 0; i < 12 && u == null; i++)
            {
                u = await Hata(() => Discord.YenidenBaslat(Port, yalnizBunlar: Discord.Listele()));
                await Task.Delay(100);
            }
            Kontrol("UDP tablosu okunamadığında otomatik kapatma yapılmıyor", Calisiyor(normal.Id) && u?.Contains("görüşme") == true);
            Discord.UdpDenetimi = Surec.UdpVar;
            HepsiniKapat();
        }
        using var ic = Baslat(uygulama, "kal");
        await Bekle(() => Discord.Listele().Count == 1, 4);
        var karar = Discord.Listele();
        using var dis = Baslat(baska, "kal");
        await Bekle(() => Discord.Listele().Count == 2, 4);
        string? hata = await Hata(() => Discord.YenidenBaslat(Port));
        Kontrol("farklı klasörlerden karışık grupta hiçbir süreç kapanmıyor", hata != null && Calisiyor(ic.Id) && Calisiyor(dis.Id));
        dis.Kill(); dis.WaitForExit();
        using var ikinci = Baslat(uygulama, "kal");
        await Bekle(() => Discord.Listele().Count == 2, 4);
        hata = await Hata(() => Discord.YenidenBaslat(Port, onaylanan: karar));
        Kontrol("onaydan sonra değişen gruba dokunulmuyor", hata != null && Calisiyor(ic.Id) && Calisiyor(ikinci.Id));
        Kontrol("özel adlı sürüm klasörü kapatma hedefi değil", !(karar.Single() with
            { Yol = Path.Combine(Discord.Klasor, "app-ozel", Discord.ExeAdi) }).Bizim);
        HepsiniKapat();
    }

    // 1.7.7: tek tek durumlar yerine kurallar. Kapatıp açmanın her adımında her aksilik çıkarılır, sonunda hep aynı sorular sorulur:
    // Lite kapattıysa Discord açık mı, kapatmadıysa kendi hâlinde mi, başka birinin açtığı Discord duruyor mu, mesaj doğru mu?
    static async Task Kurallar(bool otomatik, bool ilkYari)
    {
        string hazirlik = Path.Combine(Discord.Klasor, "__discord_updater_host_install_staging");
        var alan = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        Process? Acilan() => (Process?)typeof(Discord).GetField("bizim", alan)!.GetValue(null);
        var dokunulamayan = (HashSet<(int, DateTime?)>)typeof(Discord).GetField("dokunulamayan", alan)!.GetValue(null)!;
        string[] adimlar = ["basla", "liste0", "tutamak0", "son0", "bitti0", "beklendi0", "liste1", "sonuc", "ac"];
        string[] aksilikler = ["süreçler kendiliğinden kapanırsa", "kısa ömürlü süreçler doğarsa", "başka bir Discord açılırsa", "yakalama kapatılırsa", "Lite kapanırsa",
            "güncelleme başlarsa", "süre dolarsa", "UDP görünürse", "yetki okunamazsa"];
        foreach (string aksilik in ilkYari ? aksilikler[..4] : aksilikler[4..])
        {
            var ihlaller = new List<string>();
            var cikan = new List<string>(); // aksiliğin gerçekten çıktığı adımlar
            foreach (string adim in adimlar)
            {
                HepsiniKapat();
                Acilan()?.Dispose();
                typeof(Discord).GetField("bizim", alan)!.SetValue(null, null);
                Discord.Unut();
                Discord.Otomatikler.Clear();
                dokunulamayan.Clear();
                if (Directory.Exists(hazirlik)) Directory.Delete(hazirlik);
                (Discord.OtomatikIzleme, Discord.Kapaniyor, Discord.KapatmaSuresi, yetki) = (true, false, TimeSpan.FromSeconds(aksilik.StartsWith("süre dol") ? 0.6 : 5), YetkiDurumu.Normal);
                Discord.UdpDenetimi = _ => false;

                using var ana = Baslat(uygulama, "cocuk", temiz: true);
                await Bekle(() => Discord.Listele().Count == 2, 5);
                var karar = Discord.Listele();
                using var alt = Process.GetProcessById(karar.Single(x => x.Pid != ana.Id).Pid);
                _ = alt.Handle;
                Process? yabanci = null;
                bool oldu = false;
                Discord.Adim = a =>
                {
                    if (a != adim || oldu) return;
                    oldu = true;
                    switch (Array.IndexOf(aksilikler, aksilik))
                    {
                        case 0: HepsiniKapat(); break;
                        case 1: for (int i = 0; i < 3; i++) Baslat(uygulama, "erken", temiz: true).Dispose(); break;
                        case 2: yabanci = Baslat(uygulama, "kal", temiz: true); break;
                        case 3: Discord.OtomatikIzleme = false; break;
                        case 4: Discord.Kapaniyor = true; break;
                        case 5: Directory.CreateDirectory(hazirlik); break;
                        case 6: Thread.Sleep(700); break;
                        case 7: Discord.UdpDenetimi = _ => true; break;
                        case 8: yetki = YetkiDurumu.Bilinmiyor; break;
                    }
                };
                var saat = Stopwatch.StartNew();
                string? hata = await Hata(() => otomatik ? Discord.YenidenBaslat(Port, yalnizBunlar: karar) : Discord.YenidenBaslat(Port, onaylanan: karar));
                double sn = saat.Elapsed.TotalSeconds;
                Discord.Adim = _ => { };
                yetki = YetkiDurumu.Normal;
                await Task.Delay(400);
                bool Kapatti(Process p) => p.HasExited && p.ExitCode == 1; // Lite 1 ile, test -1 ile kapatır
                bool kapatti = Kapatti(ana) || Kapatti(alt);
                var acik = Discord.Listele();
                var acilan = Acilan();
                void Kural(bool dogru, string ne) { if (!dogru) ihlaller.Add($"{adim}: {ne} [{hata}]"); }
                Kural(sn < 9 && !Discord.Mesgul, $"çok sürdü ({sn:0.0} sn)");
                Kural(!kapatti || acik.Count > 0 || aksilik.StartsWith("güncelleme") && hata != null, "Discord kapalı kaldı");
                if (!kapatti)
                {
                    Kural(!otomatik || acilan == null, "kapatmadığı hâlde yeniden açtı");
                    Kural(aksilik == aksilikler[0] || !ana.HasExited && !alt.HasExited, "Discord kayboldu");
                }
                if (yabanci != null) Kural(!yabanci.HasExited, "başkasının açtığı Discord'u kapattı");
                if (hata?.Contains("dokunulmadı") == true) Kural(!kapatti, "kapattığı hâlde dokunulmadı dedi");
                if (hata?.Contains("yeniden denenecek") == true) Kural(acik.Any(x => !dokunulamayan.Contains((x.Pid, x.Baslama))), "denenmeyecek ama denenecek dedi");
                if (acilan is { HasExited: false })
                    Kural(Ortam(acilan.Id)["HTTPS_PROXY"] == (Discord.Kapaniyor ? "<yok>" : $"http://127.0.0.1:{Port}"), "yanlış proxy değişkeni");
                yabanci?.Dispose();
                if (oldu) cikan.Add(adim);
            }
            Kontrol($"kural ({(otomatik ? "otomatik" : "elle")}): {aksilik}", ihlaller.Count == 0 && cikan.Count >= 8, $"{cikan.Count} adım: {string.Join(" ;; ", ihlaller)}");
        }
        (Discord.OtomatikIzleme, Discord.Kapaniyor) = (true, false);
        if (Directory.Exists(hazirlik)) Directory.Delete(hazirlik);
    }

    static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var gercekler = Process.GetProcessesByName("Discord").Select(p => p.Id).ToList(); // sonda hâlâ açık olmalılar

        // İkinci bağımsız değişken: bölüm (1–8; yoksa hepsi). Bölümler aynı anda çalışabilir: her birinin sahte Discord'unun
        // süreç adı ve klasörü ayrıdır, birbirinin süreçlerini görmezler.
        string bolum = args.Length > 1 ? args[1] : "";
        Discord.ExeAdi = $"SahteDiscord{bolum}.exe";
        kok = Directory.CreateTempSubdirectory("altigecit-discord-").FullName;
        Discord.Klasor = Path.Combine(kok, "Discord");
        uygulama = Path.Combine(Discord.Klasor, "app-9.9.9");
        baska = Path.Combine(kok, "Baska");
        foreach (string hedef in new[] { uygulama, baska })
        {
            Directory.CreateDirectory(hedef);
            foreach (string d in Directory.GetFiles(args[0])) File.Copy(d, Path.Combine(hedef, Path.GetFileName(d)));
            if (bolum != "") File.Move(Path.Combine(hedef, "SahteDiscord.exe"), Path.Combine(hedef, Discord.ExeAdi));
        }
        Discord.YeniSinir = TimeSpan.FromSeconds(3);
        Discord.Bekleme = TimeSpan.FromSeconds(4);
        Discord.KontrolSuresi = TimeSpan.FromSeconds(4); // yeniden başlayan sahte Discord yük altında da bu süre içinde açılmış olsun
        Discord.KapatmaSuresi = TimeSpan.FromSeconds(5);
        Discord.Siteler = ["discord.com", "discordapp.com"];
        Discord.DonguSuresi = TimeSpan.Zero; // testler art arda çok kez yakalatıyor; sınırın kendisi 7. bölümde denenir
        Discord.ElleProxy = () => (false, null, null);
        DiscordKaydi.GuncelleyiciYolu = Path.Combine(kok, "Discord_updater_rCURRENT.log"); // gerçek Discord'un kaydı okunmasın
        Discord.Uyari += (m, b) => { lock (uyarilar) uyarilar.Add((m, b)); };
        Discord.Bilgi += m => { lock (bilgiler) bilgiler.Add(m); };
        // Kullanıcının Windows'unda bunlar tanımlı olsaydı: Altıgeçit'in açtığı Discord'a verilmemeli.
        Environment.SetEnvironmentVariable("NO_PROXY", "discord.com,localhost,10.0.0.0/8");
        Environment.SetEnvironmentVariable("REQUEST_METHOD", "GET");
        string biz = $"http://127.0.0.1:{Port}";

        try
        {
            if (bolum is "2") { await YeniTestler152(); return Sonuc(); }
            if (bolum is "3" or "5") { await YeniTestler153(bolum == "3", bolum == "5"); return Sonuc(); }
            if (bolum is "6") { await YeniTestler154(); return Sonuc(); }
            if (bolum is "8") { await YeniTestler155(); return Sonuc(); }
            if (bolum is "9" or "10" or "11" or "12") { await Kurallar(bolum is "9" or "10", bolum is "9" or "11"); return Sonuc(); }
            if (bolum is "7") { await YeniTestler154b(); return Sonuc(); }
            if (bolum is "4") { await YeniTestler(); return Sonuc(); }

            string yol = Path.Combine(kok,"siteler-lite.txt");
            var taslak = new Siteler.Taslak(yol);
            bool Reddedildi(string metin)
            {
                try { taslak.Kaydet(metin,false); return false; }
                catch (IOException) { return true; }
            }
            Kontrol("taslak açmak dosya oluşturmaz", !taslak.Ozel && taslak.Metin.Contains("discord.com") && !File.Exists(yol));
            Kontrol("boş veya bozuk liste diske yazılmaz", Reddedildi("# boş") && Reddedildi("discord.com\nhatalı") && !File.Exists(yol));
            Kontrol("yıldız açık onay gerektirir", Reddedildi("discord.com\n*") && !File.Exists(yol));
            string metin = "# deneme\nexample.com\nEXAMPLE.COM";
            taslak.Kaydet(metin,false);
            taslak = new Siteler.Taslak(yol);
            Kontrol("yorumlar ve tekrarlar kayıtta korunur", taslak.Ozel && taslak.Metin == metin.ReplaceLineEndings() && Siteler.Ayikla(taslak.Metin,"test").Tekrar == 1);
            File.WriteAllText(yol,"example.org");
            Kontrol("dışarıda değişen listenin üstüne yazılmaz", Reddedildi("example.net") && File.ReadAllText(yol) == "example.org");
            new Siteler.Taslak(yol).Kaydet("*",true);
            Kontrol("onaylı yıldız kaydı ve geçici dosya temizliği", File.ReadAllText(yol) == "*" && !Directory.EnumerateFiles(kok,"siteler-lite.txt.*.tmp").Any());

            Kontrol("Yardım Discord kapalı ve yakalama kapalı durumunu ayırıyor",
                Discord.BaglantiIpucu(Port, false).Contains("yakalama kapalı") && Discord.BaglantiIpucu(Port, true).Contains("Discord kapalı"));
            // 1) Elle yeniden başlatma
            var ilk = Baslat(uygulama, "kal");
            await Task.Delay(500);
            try
            {
                yetki = YetkiDurumu.Windows;
                using var kimlik = System.Security.Principal.WindowsIdentity.GetCurrent();
                bool beklenen = new System.Security.Principal.WindowsPrincipal(kimlik)
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                Kontrol("çocuk sürecin gerçek yetkisi oturumla eşleşiyor",
                    Discord.Listele().Single(x => x.Pid == ilk.Id).Yonetici == beklenen, $"(yönetici={beklenen})");
                yetki = YetkiDurumu.Yonetici;
                var mesaj = await Hata(() => Discord.YenidenBaslat(Port));
                Kontrol("yönetici istemci korunur", mesaj == Discord.YoneticiUyarisi && Calisiyor(ilk.Id));
                yetki = YetkiDurumu.Bilinmiyor;
                mesaj = await Hata(() => Discord.YenidenBaslat(Port));
                Kontrol("yetki belirsizse istemci korunur",
                    mesaj != null && mesaj != Discord.YoneticiUyarisi && Calisiyor(ilk.Id));
            }
            finally { yetki = YetkiDurumu.Normal; }
            Kontrol("Yardım yanlış yönlendirmede Discord'u kendisi kapatmıyor",
                Discord.BaglantiIpucu(Port, true).Contains("kullanmıyor") && Calisiyor(ilk.Id));
            var gorev = Discord.YenidenBaslat(Port);
            bool arkada = !gorev.IsCompleted;
            await gorev;
            Kontrol("kapatma arka planda, pencereyi bekletmiyor", arkada);
            Kontrol("açık Discord kapatıldı", !Calisiyor(ilk.Id));
            var acilan = Discord.Listele().Single();
            var o = Ortam(acilan.Pid);
            Kontrol("açılan Discord'a Altıgeçit'in ayarı verildi", o["ALL_PROXY"] == biz && o["HTTPS_PROXY"] == biz);
            Kontrol("NO_PROXY'den Discord çıkarıldı, gerisi kaldı; REQUEST_METHOD verilmedi",
                o["NO_PROXY"] == "localhost,10.0.0.0/8" && o["REQUEST_METHOD"] == "<yok>", $"({o["NO_PROXY"]}, {o["REQUEST_METHOD"]})");
            Kontrol("normal yetkiyle açılan sahte istemci tanındı", acilan.Yonetici == false);
            await Task.Delay(Discord.KontrolSuresi + TimeSpan.FromMilliseconds(300));
            var u = Takip();
            Kontrol("ayarı doğru olan Discord için uyarı yok", u.Count == 0, string.Join(" | ", u.Select(x => x.Mesaj)));

            // 2) Otomatik yakalama: kendi ikonundan yeni açılan Discord yakalanıyor
            HepsiniKapat();
            await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
            var ikon = Baslat(uygulama, "kal");
            await Task.Delay(300);
            Discord.Izle(Port);
            bool yakalandi = await Bekle(() => !Discord.Mesgul && !Calisiyor(ikon.Id) && Discord.Listele().Count == 1, 10);
            Kontrol("yeni açılan Discord yakalanıp Altıgeçit üzerinden açıldı", yakalandi && Ortam(Discord.Listele().Single().Pid)["ALL_PROXY"] == biz);
            await Task.Delay(Discord.KontrolSuresi + TimeSpan.FromMilliseconds(300));
            u = Takip();
            Kontrol("yakalanan Discord için uyarı yok", u.Count == 0, string.Join(" | ", u.Select(x => x.Mesaj)));

            // 3) Önceden açık Discord'a dokunulmuyor, ama ayarı almadığı yazılıyor
            HepsiniKapat();
            await Task.Delay(Discord.Bekleme + TimeSpan.FromMilliseconds(500));
            var eski = Baslat(uygulama, "kal", temiz: true);
            var cgi = Baslat(uygulama, "kal"); // Windows'ta REQUEST_METHOD tanımlı bir kullanıcının Discord'u
            await Task.Delay(Discord.YeniSinir + TimeSpan.FromSeconds(5.5));
            Discord.Izle(Port);
            await Task.Delay(500);
            Kontrol("önceden açık Discord'a dokunulmadı", Calisiyor(eski.Id) && Calisiyor(cgi.Id) && !Discord.Mesgul);
            u = Takip();
            string hepsi = string.Join(" | ", u.Select(x => x.Mesaj));
            Kontrol("ayarı almadan çalışan Discord Hatalar'a yazılıyor (bildirimsiz)", u.Count(x => x.Mesaj.Contains("ayarını almadan") && !x.Bildirim) == 1, hepsi);
            Kontrol("REQUEST_METHOD'lu Discord'da asıl neden yazılıyor", u.Count(x => x.Mesaj.Contains("REQUEST_METHOD") && x.Bildirim) == 1, hepsi);
            Kontrol("aynı Discord için ikinci kez yazılmıyor", Takip().Count == 0);

            // 4) Kendini yeniden başlatan Discord: ayar korunuyorsa yanlış uyarı yok (1.4.2 burada "yönetici" diyordu)
            Environment.SetEnvironmentVariable("SAHTE_MOD", "devret");
            await Discord.YenidenBaslat(Port);
            Environment.SetEnvironmentVariable("SAHTE_MOD", null);
            await Task.Delay(Discord.KontrolSuresi + TimeSpan.FromSeconds(1.5));
            u = Takip();
            Kontrol("kendini yeniden başlatan Discord için yanlış uyarı yok", u.Count == 0, string.Join(" | ", u.Select(x => x.Mesaj)));
            string surecler = string.Join(" | ", Discord.AnaSurecler().Select(x => $"{x.S.Pid} açılış {x.S.Baslama:ss.fff} ortam {(x.B?.Ortam == null ? "okunamadı" : "okundu")}"));
            Kontrol("yeniden başlama Tümü'ne yazılıyor", bilgiler.Any(b => b.Contains("kendini yeniden başlattı")),
                $"({surecler}; son iletiler: {string.Join(" / ", bilgiler.TakeLast(2))})");

            // 5) Hemen kapanan Discord
            Environment.SetEnvironmentVariable("SAHTE_MOD", "erken");
            await Discord.YenidenBaslat(Port);
            Environment.SetEnvironmentVariable("SAHTE_MOD", null);
            await Task.Delay(Discord.KontrolSuresi + TimeSpan.FromMilliseconds(800));
            u = Takip();
            Kontrol("erken çıkış süresi doğru ifade ediliyor", Discord.KapanmaSuresi(0.3) == "hemen" && Discord.KapanmaSuresi(2.1) == "2 sn içinde");
            Kontrol("erken kapanan Discord bildirimle yazılıyor", u.Count == 1 && u[0].Bildirim
                && System.Text.RegularExpressions.Regex.IsMatch(u[0].Mesaj, @"^Altıgeçit Lite'ın açtığı Discord (hemen|[1-4] sn içinde) kapandı ve yeniden açılmadı\."),
                string.Join(" | ", u.Select(x => x.Mesaj)));

            // 6) Ayarı almamış bir Discord'a devretme: uyarı var ama "yönetici" denmiyor (Windows öyle demedi)
            Environment.SetEnvironmentVariable("SAHTE_MOD", "devret-temiz");
            await Discord.YenidenBaslat(Port);
            Environment.SetEnvironmentVariable("SAHTE_MOD", null);
            await Task.Delay(Discord.KontrolSuresi + TimeSpan.FromSeconds(1.5));
            u = Takip();
            Kontrol("ayarı almamış Discord'a devretme bildirimle yazılıyor, yönetici denmiyor",
                u.Count == 1 && u[0].Mesaj.Contains("ayarını almamış") && u[0].Bildirim && !u[0].Mesaj.Contains("yönetici olarak çalışıyor"),
                string.Join(" | ", u.Select(x => x.Mesaj)));

            // 7) Discord klasörü dışındaki aynı adlı programa dokunulmuyor
            HepsiniKapat();
            var disari = Baslat(baska, "kal");
            await Task.Delay(500);
            string? hata = null;
            try { await Discord.YenidenBaslat(Port); } catch (InvalidOperationException e) { hata = e.Message; }
            Kontrol("Discord klasörü dışındaki aynı adlı programa dokunulmadı", Calisiyor(disari.Id) && hata?.Contains("Başka bir klasörden") == true, hata ?? "");

            // 8) "Yeni açıldı" kararı
            var simdi = DateTime.Now;
            Discord.Surecim Yeni(DateTime? b, string? yol = null) => new(1, 0, yol ?? Path.Combine(uygulama, Discord.ExeAdi), b, false);
            Kontrol("yeni açılan süreç yakalanır", Discord.YeniAcildi([Yeni(simdi.AddSeconds(-1))], simdi, simdi.AddSeconds(-30), false));
            Kontrol("açılış zamanı okunamayan sürece dokunulmaz", !Discord.YeniAcildi([Yeni(null)], simdi, simdi.AddSeconds(-30), false));
            Kontrol("Discord klasörü dışındaki sürece dokunulmaz", !Discord.YeniAcildi([Yeni(simdi.AddSeconds(-1), Path.Combine(baska, Discord.ExeAdi))], simdi, simdi.AddSeconds(-30), false));
            Kontrol("eski bir süreç varken dokunulmaz", !Discord.YeniAcildi([Yeni(simdi.AddSeconds(-1)), Yeni(simdi.AddMinutes(-5))], simdi, simdi.AddSeconds(-30), false));
            Kontrol("bilgisayar açılışında 3 dakikalık Discord yakalanır", Discord.YeniAcildi([Yeni(simdi.AddMinutes(-2))], simdi, simdi.AddSeconds(-30), true));

            if (bolum == "")
            {
                await YeniTestler();
                await YeniTestler152();
                await YeniTestler153(true, true);
                await YeniTestler154();
                await YeniTestler154b();
                await YeniTestler155();
            }
            return Sonuc();
        }
        finally
        {
            HepsiniKapat();
            try { Directory.Delete(kok, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        int Sonuc()
        {
            Kontrol($"gerçek Discord'a dokunulmadı{(bolum == "" ? "" : $" (bölüm {bolum})")}", gercekler.All(Calisiyor), $"({gercekler.Count} süreç)");
            Kontrol($"gerçek Discord güncelleyicisinin kaydına bakılmadı{(bolum == "" ? "" : $" (bölüm {bolum})")}", DiscordKaydi.GuncelleyiciYolu.StartsWith(kok));
            return kalan == 0 ? 0 : 1;
        }
    }
}
