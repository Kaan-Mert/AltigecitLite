// Altıgeçit Lite: sürücüsüz, yönetici izni istemeyen, kişisel DPI aşma uygulaması.
//
// AltigecitLite.exe'ye çift tıkla: proxy başlar, Windows'un otomatik proxy ayarı Altıgeçit Lite'a çevrilir. Pencereyi kapatınca geri alınır.
// Deneme seçenekleri: --sistemsiz (Windows ayarına dokunma), --penceresiz (pencere yok, ayara da dokunmaz), --port 9000,
// --kaldir (Ayarlar > Uygulamalar'dan kaldırma), --simge (pencere göstermeden saatin yanında başla; bilgisayar açılışında kullanılır),
// --kuralsiz (yalnızca --penceresiz ile: yerel test tüm hedeflere 127.0.0.1 üzerinden bağlanır),
// --hazir <ad> (kurulum: pencere çalışmaya başlayınca bu adlı sinyali işaretle), --kaldir-son (kaldırma yardımcısı, geçici klasördeki kopya).
// --sistemsiz deneme kopyası Windows ayarına, Discord'a (otomatik yakalama, "Discord'u aç") ve başlangıç ayarına dokunmaz.
//
// Nasıl çalışır: TLS'te gidilen sitenin adı (SNI) ilk pakette açık yazar, DPI da oraya bakar.
// Altıgeçit Lite bu ilk mesajı (ClientHello) site adının ortasından böler. Sunucu birleştirir, DPI birleştiremezse göremez.
// TLS şifresi ÇÖZÜLMEZ; sertifika kurulmaz, içerik okunmaz. Dışarıya yalnızca hedef siteye ve DNS için
// 1.1.1.1 / 8.8.8.8'e bağlanır. Diske log yazmaz.

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

// EXE'nin yanına (ör. İndirilenler klasörüne) konmuş sahte bir DLL yüklenmesin: sistem DLL'leri yalnızca System32'den.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

static class Program
{
    [DllImport("kernel32.dll")]
    static extern bool SetDefaultDllDirectories(uint yerler);

    [STAThread]
    static int Main(string[] args)
    {
        SetDefaultDllDirectories(0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32: Windows'un sonradan yükledikleri için de aynı kural

        // Penceresiz test çıktısının sözleşmesi sabit kalır.
        if (!args.Contains("--penceresiz"))
        {
            string? tercih = args.Contains("--kaldir-son") ?
                Environment.GetEnvironmentVariable("ALTIGECITLITE_HELPER_LANG") : Kayit.DilOku();
            Dil.Ingilizce = Dil.Belirle(tercih, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        }
        int portArg = Array.IndexOf(args, "--port");
        int port = portArg < 0 ? 8881 : portArg + 1 < args.Length && int.TryParse(args[portArg + 1], out int p) ? p : 0;
        if (port is < 1 or > 65535)
        {
            string Gecersiz = Dil.Sec("--port 1 ile 65535 arasında bir sayı olmalı.", "--port must be a number between 1 and 65535.");
            if (args.Contains("--penceresiz")) { Console.OutputEncoding = Encoding.UTF8; Console.WriteLine(Gecersiz); }
            else MessageBox.Show(Gecersiz, "Altıgeçit Lite", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return GuvenliDosya.BaslatilamadiKodu;
        }

        if (args.Contains("--penceresiz"))
        {
            Console.OutputEncoding = Encoding.UTF8;
            Proxy.Loglandi += (satir, _) => Console.WriteLine(satir);
            Proxy.AyrintiliSonuc = true; // her bağlantının sonucu da yazılsın: testler bunu okur
            Discord.Etkin = false;
            try
            {
                var liste = Siteler.Oku();
                Proxy.Baslat(port, liste.Adlar, args.Contains("--kuralsiz"));
            }
            catch (Exception e) when (KurulumIslemi.Beklenen(e) || e is SocketException)
            {
                Console.WriteLine(string.Format(Dil.Sec("Başlatılamadı. {0}", "Could not start. {0}"), e.Message));
                return GuvenliDosya.BaslatilamadiKodu;
            }
            Console.WriteLine(string.Format(Dil.Sec("Altıgeçit Lite 127.0.0.1:{0} adresinde çalışıyor.", "Altıgeçit Lite is running at 127.0.0.1:{0}."), port));
            Thread.Sleep(Timeout.Infinite);
        }

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);
        if (args.Contains("--kaldir-son")) return Kurulum.KaldirSon(args);
        if (args.Contains("--kaldir")) return Kurulum.Kaldir();
        if (args.Length == 0 && Kurulum.GerekirseKur()) return 0; // dağıtım EXE'si: kurup kurulan kopyayı açar

        // Windows ayarını aynı anda tek Altıgeçit Lite yönetsin, port farklı olsa bile.
        bool sistemsiz = args.Contains("--sistemsiz");
        Discord.Etkin = !sistemsiz; // deneme kopyası Discord'u kapatıp açmaz
        using var tek = GuvenliDosya.Kilit.Al(sistemsiz ? $@"Local\AltigecitLite-{port}" : @"Local\Altigecit");
        bool simge = args.Contains("--simge");
        if (tek == null)
        {
            bool kurulum = GuvenliDosya.Kilit.Var(@"Local\AltigecitLite-kurulum");
            if (!simge && !args.Contains("--hazir")) MessageBox.Show(kurulum ? Dil.Sec("Altıgeçit Lite şu anda kuruluyor ya da kaldırılıyor. O bitince tekrar aç.", "Altıgeçit Lite is being installed or removed. Try again when it finishes.")
                : Dil.Sec("Altıgeçit veya Lite zaten açık. Windows yönlendirmesini yalnızca bir sürüm yönetebilir. Geçiş için açık sürümü tepsi simgesinden kapat.", "Altıgeçit or Lite is already open. Only one version can manage Windows routing. Close the running version from the system tray first."), "Altıgeçit Lite");
            return GuvenliDosya.ZatenAcikKodu; // kurulum bunu hata saymaz, geri dönmez
        }
        // Kurulum açılışı bekliyorsa hata penceresi okunurken süresi dolmasın, üstüne "açılmadı" uyarısı çıkmasın.
        void Hata(string metin) => HazirSinyali.OnayBekle(args, () => { MessageBox.Show(metin, "Altıgeçit Lite", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; });
        Siteler.Liste siteler;
        try
        {
            siteler = Siteler.Oku();
            Discord.Siteler = Siteler.Varsayilan;
            Proxy.Baslat(port, siteler.Adlar);
        }
        catch (Exception e) when (KurulumIslemi.Beklenen(e))
        {
            Hata(string.Format(Dil.Sec("Site listesi okunamadı. Windows ayarı değiştirilmedi.\n\n{0}", "Could not read the site list. Windows settings were not changed.\n\n{0}"), e.Message));
            return GuvenliDosya.BaslatilamadiKodu;
        }
        catch (SocketException e)
        {
            Hata(string.Format(Dil.Sec("Altıgeçit Lite başlatılamadı, {0} numaralı port kullanılamıyor.\n\n{1}", "Could not start Lite. Port {0} is unavailable.\n\n{1}"), port, e.Message));
            return GuvenliDosya.BaslatilamadiKodu;
        }

        using var pencere = new Pencere(port, simge, sistemsiz, siteler.Bilgi, () => siteler.Bilgi); // ayardan önce: pencere kurulamazsa Windows'a hiç dokunulmamış olsun
        AppDomain.CurrentDomain.UnhandledException += (_, _) => SistemProxy.KapanistaGeriAl();
        try
        {
            bool Onay() => !simge && HazirSinyali.OnayBekle(args, () => MessageBox.Show(Dil.Sec("Windows'ta etkin bir otomatik proxy betiği var. Altıgeçit Lite açıkken bu betik yerine kendi kuralları kullanılır. ", "A proxy setup script is active in Windows. While running, Lite will use its own rules in place of that script. ") +
                Dil.Sec("Liste dışı siteler doğrudan bağlanır. İş veya okul ağı kullanıyorsan yöneticine danış. Devam edilsin mi?", "Sites outside the list will connect directly. On a work or school network, check with your administrator. Continue?"),
                "Altıgeçit Lite", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
            if (!sistemsiz && !SistemProxy.Ayarla(SistemProxy.Adres(port), Onay))
            {
                if (simge) MessageBox.Show(Dil.Sec("Etkin proxy betiğin korundu. Altıgeçit Lite başlamadı. Kullanmak istersen kısayolundan aç.", "Your active proxy script was preserved. Lite did not start. Use the shortcut to open it manually."), "Altıgeçit Lite");
                return GuvenliDosya.BaslatilamadiKodu;
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception || KurulumIslemi.Beklenen(e))
        {
            Hata(string.Format(Dil.Sec("Altıgeçit Lite başlatılamadı.\n\n{0}", "Altıgeçit Lite could not start.\n\n{0}"), e.Message));
            return GuvenliDosya.BaslatilamadiKodu;
        }
        // Kurulum bekliyorsa: pencerenin mesaj döngüsü çalışmaya başlayınca haber ver (döngüden önce çökerse kurulum geri döner).
        // Kurulu kopya çalıştığına göre güncellemeden kalan yedek de o zaman silinir.
        // Hazır olmadan arayüzde hata olursa: Windows ayarını geri al ve 1 koduyla kapan (kurulum bunu çöküş sayıp önceki sürüme döner).
        // Kurulum beklemiyorsa önce kullanıcıya söyle; bekliyorsa mesaj kurulumun beklemesini uzatmasın.
        bool hazir = false;
        HazirSinyali.Bagla(args, () =>
        {
            hazir = true;
            if (Kurulum.Kurulu) GuvenliDosya.Sil(GuvenliDosya.Yedek(Kurulum.KuruluExe));
        }, e =>
        {
            SistemProxy.KapanistaGeriAl();
            if (!args.Contains("--hazir")) MessageBox.Show(string.Format(Dil.Sec("Altıgeçit Lite açılırken bir hata oldu ve kapanıyor.\n\n{0}", "Altıgeçit Lite encountered a startup error and will close.\n\n{0}"), e.Message), "Altıgeçit Lite",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        });
        try { pencere.IzlemeyiBaslat(); Application.Run(pencere); }
        finally
        {
            // Form kapandığında ilk deneme yapıldı. Geçici hata varsa bir kez daha dene.
            if (!SistemProxy.KapanistaGeriAl() && !pencere.OturumKapaniyor &&
                (hazir || !args.Contains("--hazir")))
                MessageBox.Show(Dil.Sec("Windows proxy ayarı geri yüklenemedi. Kurtarma kaydı korundu. Önce bu uyarıyı kapat. Ardından Altıgeçit Lite’ı açıp kapat. ", "Could not restore the Windows proxy settings. The recovery file was kept. Close this warning, then open and close Lite. ") +
                    Dil.Sec("Sorun sürerse Windows ağ ayarlarında otomatik proxy betiğini kontrol et.", "If the problem persists, check the automatic proxy script in Windows network settings."),
                    "Altıgeçit Lite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return 0;
    }
}

sealed class Pencere : Form
{
    const string YakalamaKapali = "otomatik-yakalama-kapali.txt"; // dosya varsa kutucuk kapalı
    readonly TextBox gunluk = new()
    {
        Name = "gunluk", Multiline = true, ReadOnly = true, TabStop = true, ScrollBars = ScrollBars.Vertical,
        Size = new Size(420, 150), Margin = new Padding(0, 6, 0, 0),
    };
    readonly LiteSekme ozet = Sekme(nameof(ozet)), hatalar = Sekme(nameof(hatalar)), tumu = Sekme(nameof(tumu)), tani = Sekme(nameof(tani));
    readonly FlowLayoutPanel taniDugmeleri;
    readonly MetinAlani gunlukAlani;
    readonly AyrintiPaneli panel;
    readonly LiteDugme ayrac = new() {
        Name = "ayrac", Simge = Isaret.Panel, Size = new Size(118,34), Margin = Padding.Empty,
        FlatAppearance = { BorderSize=0 }
    };
    LiteSekme? sonSekme;
    bool PanelAcik => sonSekme?.Checked == true;
    readonly LiteDugme hataBaglantisi = new()
    {
        Visible = false, AutoSize = true, Margin = new Padding(0, 6, 0, 0),
        TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat
    };
    bool sekmeSecildi;
    bool ilkDenetim = true;
    readonly LiteDugme buyut = new() { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
    readonly Font taniYazisi = new("Consolas", 9);
    readonly NotifyIcon tepsi = new() { Visible = false };
    readonly List<(string Satir, bool Hata)> satirlar = []; // yalnızca bellekte, Altıgeçit Lite kapanınca yok olur
    readonly int port;
    readonly CheckBox yakala;

    bool simgedeBasla;
    readonly LiteDugme yenile;
    int taniSirasi, dilSirasi;
    string? sonIzlemeHatasi;
    string[]? sonDns; // son "Yenile"nin DNS sonucu: panoya kopyalanan özete de girsin
    readonly CheckBox ayrinti = new() { Name = "ayrinti", AutoSize = true, Margin = new Padding(0, 9, 0, 0) };

    readonly System.Windows.Forms.Timer izle = new() { Interval = 1000 };
    public void IzlemeyiBaslat() => izle.Start();

    public Pencere(int port, bool simge, bool sistemsiz, string listeBilgisi, Func<string>? guncelListe = null)
    {
        this.port = port;
        simgedeBasla = simge;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Altıgeçit Lite   " + Application.ProductVersion;
        Font = new Font("Segoe UI", 10f);
        Icon = tepsi.Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true; // liste gizlenince pencere küçülür
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        bool koyu = Kayit.Oku("tema.txt") switch { "gece" => true, "gun" => false, _ => SystemColors.Window.GetBrightness() < .5f };
        var durum = new Manzara(koyu, listeBilgisi, BaglantiYardimi.Durum(port, sistemsiz));
        var baslik = new PencereBasligi();
        void BasligiBoya()
        {
            if (IsHandleCreated && !IsDisposed) baslik.Uygula(Handle, durum.GokRenkleri().Ust);
        }
        durum.GokDegisti += BasligiBoya;
        HandleCreated += (_, _) => { baslik.Sifirla(); BasligiBoya(); };
        SystemColorsChanged += (_, _) => { baslik.Sifirla(); BasligiBoya(); };
        var aciklama = new Label { AutoSize = true, MaximumSize = new Size(463, 0), Margin = new Padding(0, 12, 0, 8) };
        var yardim = new LiteDugme { AccessibleDescription = Dil.Sec("Discord ve yönlendirme sorunlarını kontrol et", "Check Discord and routing issues"),
            Simge = Isaret.Yardim, Size = new Size(158,34), Margin = Padding.Empty };
        bool YakalamaAcik()
        {
            try { return Kayit.OkuKesin(YakalamaKapali) == null; }
            catch (Exception e) when (KurulumIslemi.Beklenen(e))
            {
                SistemProxy.Bildirimler.Enqueue(Dil.Sec("Yakalama tercihi okunamadı. Bu oturumda otomatik yakalama kapalı.", "Could not read the detection preference. Automatic detection is off for this session."));
                return false;
            }
        }
        yakala = new LiteAnahtar
        {
            AutoSize = true, Margin = new Padding(0, 10, 0, 0),
            Checked = !sistemsiz && YakalamaAcik(),
            Enabled = !sistemsiz, // deneme kopyası Discord'u yakalamaz ve kurulu Altıgeçit Lite'ın ayarını değiştirmez
        };
        yardim.Click += async (_, _) =>
        {
            yardim.Enabled = false;
            int dilNo = dilSirasi;
            string ipucu;
            bool otomatik = yakala.Checked;
            try { ipucu = await Task.Run(() => Discord.BaglantiIpucu(port, otomatik)); }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                        or System.ComponentModel.Win32Exception)
            { ipucu = string.Format(Dil.Sec("Discord durumu okunamadı: {0}", "Could not check Discord. {0}"), e.Message); }
            finally { if (!IsDisposed) yardim.Enabled = true; }
            if (IsDisposed || !Visible || dilNo != dilSirasi) return;
            var anlik = BaglantiYardimi.Durum(port, sistemsiz);
            durum.Durum(anlik);
            TaskDialog.ShowDialog(this, new TaskDialogPage {
                Caption = Text, Heading = Dil.Sec("Bağlantıyı kontrol et", "Check your connection"),
                Text = ipucu + "\n\n" + BaglantiYardimi.Metin(anlik, BaglantiYardimi.GoodbyeCalisiyor()),
                Buttons = { TaskDialogButton.Close }, AllowCancel = true
            });
        };
        bool baslangicta = false;
        try { baslangicta = Baslangic.Acik; } catch (Exception e) when (KayitDefteriHatasi(e)) { }
        var baslat = new LiteAnahtar { Checked = baslangicta, Enabled = !sistemsiz };
        baslat.Click += (_, _) =>
        {
            if (baslat.Checked && Baslangic.KlasikKaydiVar())
            {
                baslat.Checked = false;
                MessageBox.Show(this, Dil.Sec("Klasik Altıgeçit için bir başlangıç kaydı var. İki sürümün aynı anda başlamaması için önce klasik sürümde Windows ile başlatmayı kapat.", "Classic Altıgeçit already starts with Windows. Turn off startup in the classic version first."), Text);
                return;
            }
            try { Baslangic.Acik = baslat.Checked; }
            catch (Exception e) when (KayitDefteriHatasi(e))
            {
                baslat.Checked = !baslat.Checked;
                MessageBox.Show(this, string.Format(Dil.Sec("Başlangıç ayarı değiştirilemedi: {0}", "Could not change the startup setting. {0}"), e.Message), "Altıgeçit Lite");
            }
        };
        void Anlat() => aciklama.Text = listeBilgisi + "\n" + (sistemsiz ? Dil.Sec("Deneme modunda otomatik yakalama kapalı.", "Automatic detection is off in test mode.") : yakala.Checked
            ? Dil.Sec("Discord’u kendi simgesinden açabilirsin.", "You can open Discord from its own icon.")
            : Dil.Sec("Discord için yukarıdaki açma düğmesini kullan.", "Use the Open Discord button above.")) +
            Dil.Sec("\nKüçültünce arka planda çalışır. Kapatınca yönlendirme sona erer.", "\nMinimize to keep Lite running. Closing it stops routing.");
        yakala.CheckedChanged += (_, _) =>
        {
            if (!Kayit.Yaz(YakalamaKapali, yakala.Checked ? null : "1"))
                MessageBox.Show(this, Dil.Sec("Tercih kaydedilemedi. Değişiklik yalnızca bu oturumda geçerli.", "Could not save your preference. This change lasts until you close Lite."), "Altıgeçit Lite");
            Discord.OtomatikIzleme = yakala.Checked;
            if (!yakala.Checked) Discord.Unut();
            Anlat();
            if (ozet.Checked) DurumBoyu();
        };
        var discord = new LiteDugme { Simge = Isaret.Ac, Font = new Font("Segoe UI Semibold", 10f) };
        discord.Disposed += (_,_) => discord.Font.Dispose();
        discord.Enabled = !sistemsiz;
        discord.Click += async (_, _) =>
        {
            discord.Enabled = false;
            izle.Stop(); // onay penceresinin mesaj döngüsünde otomatik yakalama çalışmasın
            try
            {
                var onaylanan = Discord.Listele();
                if (onaylanan.Count > 0 && MessageBox.Show(this, Dil.Sec("Discord zaten açık. Kapatıp Altıgeçit Lite üzerinden yeniden açayım mı? Görüşmedeysen kesilir.", "Discord is already running. Restart it through Lite? This will disconnect any active call."),
                        "Altıgeçit Lite", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                if (IsDisposed) return; // soru açıkken tepsiden kapatıldı
                elleAciliyor = true;
                await Discord.YenidenBaslat(port, onaylanan: onaylanan);
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                        or System.ComponentModel.Win32Exception)
            {
                if (IsDisposed) return;
                Uyar(string.Format(Dil.Sec("Discord açılamadı: {0}", "Could not open Discord. {0}"), e.Message), bildirim: false); // ekran görüntüsünde de görünsün
                MessageBox.Show(this, string.Format(Dil.Sec("Discord açılamadı: {0}", "Could not open Discord. {0}"), e.Message), "Altıgeçit Lite");
            }
            finally { elleAciliyor = false; if (!IsDisposed) { izle.Start(); discord.Enabled = Discord.Etkin && !Discord.Mesgul; } }
        };
        var liste = new LiteDugme { Simge = Isaret.Liste, Margin = new Padding(0) };
        bool kaydedildi = false;
        liste.Click += (_, _) =>
        {
            try
            {
                using var duzenleyici = new ListePenceresi(this, koyu, new Siteler.Taslak());
                if (duzenleyici.ShowDialog(this) == DialogResult.OK)
                {
                    kaydedildi = true;
                    liste.Text = Dil.Sec("Kaydedildi · Düzenle", "Saved · Edit");
                }
            }
            catch (Exception e) { MessageBox.Show(this, string.Format(Dil.Sec("Liste açılamadı: {0}", "Could not open the list. {0}"), e.Message), "Altıgeçit Lite"); }
        };

        yenile = new LiteDugme { AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 6, 8, 0) };
        yenile.Click += (_, _) => TaniGoster(dnsDene: true);
        var kopyala = new LiteDugme { Name = "kopyala", AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 6, 8, 0) };
        int kopyaNo = 0;
        kopyala.Click += async (_, _) =>
        {
            // Ekranda ayrıntılı görünüm açık olsa bile panoya her zaman paylaşılabilir özet gider.
            bool yakalama = yakala.Checked;
            int buKopya = ++kopyaNo;
            string[]? dns = sonDns;
            try
            {
                string metin = await Task.Run(() => Tani.Rapor(port, yakalama, dns, paylasim: true));
                if (IsDisposed || kopyala.IsDisposed || buKopya != kopyaNo) return;
                Clipboard.SetText(metin.ReplaceLineEndings("\r\n"));
                kopyala.Text = Dil.Sec("Kopyalandı", "Copied");
                await Task.Delay(1600);
                if (buKopya == kopyaNo && !kopyala.IsDisposed) kopyala.Text = Dil.Sec("Panoya kopyala", "Copy to clipboard");
            }
            catch (Exception e)
            {
                if (IsDisposed || kopyala.IsDisposed || buKopya != kopyaNo) return;
                kopyala.Text = Dil.Sec("Panoya kopyala", "Copy to clipboard");
                MessageBox.Show(this, string.Format(Dil.Sec("Kopyalanamadı: {0}", "Could not copy. {0}"), e.Message), "Altıgeçit Lite");
            }
        };
        ayrinti.CheckedChanged += (_, _) => { if (tani.Checked) TaniGoster(dnsDene: false); };
        buyut.Click += (_, _) => RaporPenceresi();
        taniDugmeleri = Sira(0, yenile, kopyala, buyut, ayrinti);
        taniDugmeleri.MaximumSize = new Size(466, 0);
        taniDugmeleri.WrapContents = true;
        taniDugmeleri.Visible = false;

        aciklama.Visible = false;
        gunlukAlani = new MetinAlani(gunluk) { Visible=false };
        var sekmeler = Sira(0, ozet, hatalar, tumu, tani);
        sekmeler.Margin = new Padding(0,0,0,4);
        panel = new AyrintiPaneli(sekmeler, aciklama, gunlukAlani, taniDugmeleri);
        panel.Gecis += t => { ayrac.Aciklik = t; ayrac.Invalidate(); };
        ayrac.Click += (_,_) =>
        {
            if (PanelAcik) Daralt();
            else
            {
                var hedef = sonSekme ?? ozet;
                hedef.Checked = true;
                hedef.Focus();
            }
        };
        hataBaglantisi.Click += (_, _) => { hatalar.Checked = true; hatalar.Focus(); };
        foreach (var s in new[] { ozet, hatalar, tumu, tani })
        {
            s.Tekrar += Daralt;
            s.CheckedChanged += (_, _) =>
            {
                if (!s.Checked) return;
                sonSekme = s;
                sekmeSecildi = true;
                if (hatalar.Checked) hataBaglantisi.Visible = false;
                aciklama.Visible = ozet.Checked;
                Listele();
                ayrac.AccessibleName = Dil.Sec("Ayrıntıları kapat", "Hide details");
                panel.Ayarla(true, Visible);
            };
        }

        var duzen = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty
        };
        var govde = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = Padding.Empty, Padding = new Padding(22, 16, 22, 8)
        };
        foreach (var b in new[] { discord, liste })
        {
            b.AutoSize = false;
            b.Size = new Size(227, 40);
        }
        discord.Margin = new Padding(0,0,12,0);
        yakala.AutoSize = baslat.AutoSize = false;
        yakala.Size = baslat.Size = new Size(227,34);
        yakala.Margin = discord.Margin;
        baslat.Margin = Padding.Empty;
        var alt = new Panel { Size=new Size(466,34), Margin = new Padding(0,6,0,0) };
        ayrac.Dock = DockStyle.Left;
        yardim.Dock = DockStyle.Right;
        var dil = new LiteDugme { Name = "dil", Simge = Isaret.Dunya, Size = new Size(106,34),
            Left = 180, Margin = Padding.Empty, FlatAppearance = { BorderSize = 0 } };
        alt.Controls.AddRange([ayrac, dil, yardim]);
        var ayirici = new Panel { Size=new Size(466,1), Margin=new Padding(0,8,0,0) };
        govde.Controls.AddRange([Sira(0, discord, liste), Sira(6, yakala, baslat), hataBaglantisi, panel, ayirici, alt]);
        duzen.Controls.AddRange([durum, govde]);
        Controls.Add(duzen);
        // Ara karelerde düzeni yeniden ölçmek yerine yalnızca alt kenarı taşı.
        // Son karede normal yerleşim denetimlere ve DPI değerine göre tamamlanır.
        panel.BoyDegistir = boy =>
        {
            int fark = boy - panel.Height;
            SuspendLayout();
            duzen.SuspendLayout();
            govde.SuspendLayout();
            try
            {
                panel.Height = boy;
                ayirici.Top += fark;
                alt.Top += fark;
                govde.Height += fark;
                duzen.Height += fark;
                Height += fark;
            }
            finally
            {
                govde.ResumeLayout(false);
                duzen.ResumeLayout(false);
                ResumeLayout(false);
            }
        };
        var dugmeler = new[] { discord, liste, yenile, kopyala, buyut, yardim, dil };
        void Gorunum()
        {
            if (SystemInformation.HighContrast)
            {
                BackColor = govde.BackColor = gunluk.BackColor = SystemColors.Window;
                ForeColor = govde.ForeColor = gunluk.ForeColor = SystemColors.WindowText;
                ayrac.BackColor = hataBaglantisi.BackColor = SystemColors.Window;
                ayrac.ForeColor = hataBaglantisi.ForeColor = ayirici.BackColor = SystemColors.WindowText;
                foreach (var b in dugmeler.Cast<Control>().Concat(sekmeler.Controls.Cast<Control>()))
                {
                    b.BackColor = SystemColors.Window;
                    b.ForeColor = SystemColors.WindowText;
                }
                return;
            }
            foreach (var kutu in new[] { yakala, baslat, ayrinti }) kutu.FlatStyle = FlatStyle.Flat;
            foreach (var b in dugmeler)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = b == yardim || b == dil ? 0 : 1;
            }
            hataBaglantisi.FlatAppearance.BorderSize = 0;
            foreach (RadioButton b in sekmeler.Controls)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
            }
        }
        void Renkler(float t)
        {
            if (SystemInformation.HighContrast) return;
            Color renk(int a,int b) => Manzara.Karistir(a,b,t);
            // Ara karelerde ön plan ve zemin aynı griye dönüşmesin.
            Color Yazi(Color zemin, int gun, int gece)
            {
                float parlaklik = (zemin.R*0.213f + zemin.G*0.715f + zemin.B*0.072f)/255;
                return parlaklik > .46f
                    ? Manzara.Karistir(0,gun,Math.Clamp((parlaklik-.46f)/.24f,0,1))
                    : Manzara.Karistir(gece,0xffffff,Math.Clamp((parlaklik-.31f)/.15f,0,1));
            }
            // Pencerenin tamamına her karede renk yaymak, gökyüzünü de yeniden çizdirir.
            var zemin = govde.BackColor = renk(0xfdfdfb,0x15232c);
            var metin = govde.ForeColor = Yazi(zemin,0x172f30,0xedf4f5);
            if (t is 0 or 1) { BackColor = zemin; ForeColor = metin; }
            gunluk.BackColor = renk(0xf4f7f5,0x192d38);
            gunluk.ForeColor = Yazi(gunluk.BackColor,0x172f30,0xedf4f5);
            var vurgu = renk(0x105948,0x8cd6bd);
            var baglanti = Yazi(zemin,0x105948,0x8cd6bd);
            ayrac.BackColor = zemin;
            ayrac.ForeColor = baglanti;
            ayirici.BackColor = renk(0xdce6e2,0x30444e);
            foreach (var b in dugmeler)
            {
                b.FlatAppearance.BorderColor = b == discord ? vurgu : renk(0xcddbd6,0x435b66);
                b.BackColor = b == discord ? vurgu : zemin;
                b.ForeColor = b == discord ? Yazi(vurgu,0x092f28,0xffffff) : b == liste || b == yardim ? metin : baglanti;
            }
            hataBaglantisi.BackColor = renk(0xfff1df,0x483227);
            hataBaglantisi.ForeColor = Yazi(hataBaglantisi.BackColor,0x8a3615,0xffdaaa);
            foreach (RadioButton b in sekmeler.Controls)
            {
                b.FlatAppearance.CheckedBackColor = renk(0xdcefe6,0x22453e);
                b.ForeColor = b.Checked ? Yazi(b.FlatAppearance.CheckedBackColor,0x172f30,0xedf4f5) : metin;
                b.BackColor = zemin;
            }
        }
        Gorunum();
        Renkler(koyu ? 1 : 0);
        SystemColorsChanged += (_, _) => { Gorunum(); Renkler(koyu ? 1 : 0); Invalidate(true); };
        durum.GovdeKaresi += Renkler;
        durum.TemaIstegi += () =>
        {
            koyu = !koyu;
            durum.Tema(koyu);
            if (!sistemsiz && !Kayit.Yaz("tema.txt", koyu ? "gece" : "gun"))
                Uyar(Dil.Sec("Tema tercihi kaydedilemedi.", "Could not save your theme preference."), false);
        };
        int kontrol = 0;
        void Yenile()
        {
            if (Visible) durum.Durum(BaglantiYardimi.Durum(port, sistemsiz));
        }
        Shown += (_, _) => Yenile();
        VisibleChanged += (_, _) =>
        {
            if (Visible) Yenile();
            else { durum.Gizlendi(); panel.Bitir(); }
        };
        izle.Tick += (_, _) => { if (Visible && ++kontrol % 5 == 0) Yenile(); };
        DpiChanged += (_, _) => BeginInvoke(() =>
        {
            if (!IsDisposed) panel.Ayarla(PanelAcik, false);
        });
        ActiveControl = discord;

        DateTime? ilkTik = null;
        Discord.OtomatikIzleme = yakala.Checked;
        izle.Tick += (_, _) =>
        {
            // Bilgisayar açılışı izni ilk 15 saniye sürer: ilk bakışta süreç bilgisi okunamazsa ya da Discord o an yoksa hak kaybolmasın.
            ilkTik ??= DateTime.Now;
            bool ilkBakis = simge && DateTime.Now - ilkTik < TimeSpan.FromSeconds(15);
            discord.Enabled = Discord.Etkin && !Discord.Mesgul;
            while (SistemProxy.Bildirimler.TryDequeue(out string? b)) Uyar(b); // açılışta saklanan bozuk proxy yedeği gibi
            try
            {
                // Önce yakalama: bilgisayar açılışında Discord'u yeniden başlatacaksa Takip onu "ayarsız" diye yazmasın.
                if (yakala.Checked && Discord.Etkin) Discord.Izle(port, ilkBakis);
                Discord.Takip(port, yakala.Checked);
                sonIzlemeHatasi = null;
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                        or System.ComponentModel.Win32Exception)
            {
                if (e.Message != sonIzlemeHatasi) Uyar(string.Format(Dil.Sec("Discord izlenemedi: {0}", "Could not monitor Discord. {0}"), e.Message), bildirim: false); // her saniye tekrar yazma
                sonIzlemeHatasi = e.Message;
            }
            finally { ilkDenetim = false; }
        };
        void Pencerede(Action a) { try { BeginInvoke(a); } catch (InvalidOperationException) { } } // pencere kapanmış
        Discord.Uyari += (mesaj, bildirim) => Pencerede(() => Uyar(mesaj, bildirim));
        Discord.Bilgi += mesaj => Pencerede(() => Ekle($"{DateTime.Now:HH:mm:ss}  {mesaj}", false));
        FormClosed += (_, _) => { izle.Dispose(); taniYazisi.Dispose(); };

        var menu = new ContextMenuStrip();
        var goster = menu.Items.Add("", null, (_, _) => Goster());
        var cikis = menu.Items.Add("", null, (_, _) => Close());
        void EtiketleriGuncelle()
        {
            yardim.Text = Dil.Sec("Bağlantı yardımı", "Connection help");
            discord.Text = Dil.Sec("Discord'u aç", "Open Discord");
            yakala.Text = Dil.Sec("Discord'u otomatik yakala", "Auto-detect Discord");
            baslat.Text = Dil.Sec("Windows ile başlat", "Start with Windows");
            yenile.Text = Dil.Sec("Yenile (DNS'i de dene)", "Refresh and test DNS");
            buyut.Text = Dil.Sec("Genişlet", "Expand");
            ayrinti.Text = Dil.Sec("Ayrıntılar (yalnızca bu bilgisayar için)", "Local details (this PC only)");
            tani.Text = Dil.Sec("Tanılama", "Diagnostics");
            ozet.Text = Dil.Sec("Durum", "Status");
            tumu.Text = Dil.Sec("Kayıtlar", "Logs");
            ayrac.Text = Dil.Sec("Ayrıntılar", "Details");
            tepsi.Text = Dil.Sec("Altıgeçit Lite açık", "Altıgeçit Lite is running");
            dil.Text = Dil.Sec("English", "Türkçe");
            dil.AccessibleName = Dil.Sec("Switch to English", "Türkçeye geç");
            goster.Text = Dil.Sec("Göster", "Show");
            cikis.Text = Dil.Sec("Altıgeçit Lite'ı kapat", "Exit Altıgeçit Lite");
            yardim.AccessibleDescription = Dil.Sec("Discord ve yönlendirme sorunlarını kontrol et", "Check Discord and routing issues");
            liste.Text = kaydedildi ? Dil.Sec("Kaydedildi · Düzenle", "Saved · Edit") : Dil.Sec("Site listesini düzenle", "Edit site list");
            kopyala.MinimumSize = Size.Empty;
            kopyala.Text = Dil.Sec("Panoya kopyala", "Copy to clipboard");
            kopyala.MinimumSize = kopyala.GetPreferredSize(Size.Empty);
            ayrac.AccessibleName = PanelAcik ? Dil.Sec("Ayrıntıları kapat", "Hide details") : Dil.Sec("Ayrıntıları aç", "Show details");
            HataSayisiniGoster();
            HataEtiketi();
            Anlat();
        }
        EtiketleriGuncelle();
        dil.Click += (_, _) =>
        {
            panel.Bitir();
            Dil.Ingilizce = !Dil.Ingilizce;
            dilSirasi++;
            kopyaNo++;
            sonDns = null;
            listeBilgisi = guncelListe?.Invoke() ?? listeBilgisi;
            durum.DilDegisti(listeBilgisi);
            EtiketleriGuncelle();
            Listele();
            panel.Ayarla(PanelAcik, false);
            if (!sistemsiz && !Kayit.DilYaz(Dil.Ingilizce))
                Uyar(Dil.Sec("Dil kaydedilemedi. Seçimin yalnızca bu oturumda geçerli.",
                    "Could not save your language. This choice applies to this session only."), false);
        };
        tepsi.ContextMenuStrip = menu;
        tepsi.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Goster(); };

        Proxy.Loglandi += (satir, hata) =>
        {
            try { BeginInvoke(() => Ekle(satir, hata)); }
            catch (InvalidOperationException) { } // pencere kapanmış
        };
    }

    enum HataKonusu { Genel, Discord, Dns, Proxy }
    HataKonusu sonKonu;
    void HataEtiketi()
    {
        string konu = sonKonu switch
        {
            HataKonusu.Discord => Dil.Sec("Discord uyarısı", "Discord warning"),
            HataKonusu.Dns => Dil.Sec("DNS uyarısı", "DNS warning"),
            HataKonusu.Proxy => Dil.Sec("Proxy uyarısı", "Proxy warning"),
            _ => Dil.Sec("Yeni bir sorun bildirildi", "A new issue was detected")
        };
        hataBaglantisi.Text = konu + Dil.Sec("    ·    Hatayı incele  →", "    ·    View error  →");
    }

    int HataSayisiniGoster()
    {
        int adet = satirlar.Count(s => s.Hata);
        hatalar.Text = adet == 0 ? Dil.Sec("Hatalar", "Errors") : string.Format(Dil.Sec("Hatalar ({0})", "Errors ({0})"), adet);
        return adet;
    }

    static bool KayitDefteriHatasi(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    void Daralt()
    {
        if (!PanelAcik) return;
        ayrac.Focus();
        sonSekme!.Checked = false;
        ayrac.AccessibleName = Dil.Sec("Ayrıntıları aç", "Show details");
        panel.Ayarla(false, Visible);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && PanelAcik) { Daralt(); return true; }
        return base.ProcessCmdKey(ref msg,keyData);
    }

    static LiteSekme Sekme(string kimlik) => new()
    {
        Name = kimlik, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 0, 4, 0),
    };

    static FlowLayoutPanel Sira(int ustBosluk, params Control[] icerik)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, ustBosluk, 0, 0) };
        p.Controls.AddRange(icerik);
        return p;
    }

    // Hatalar sekmesine yaz; istenirse pencere gizliyken de görülsün diye bildirim göster.
    void Uyar(string mesaj, bool bildirim = true)
    {
        Ekle($"{DateTime.Now:HH:mm:ss}  {mesaj}", true);
        if (bildirim && tepsi.Visible) tepsi.ShowBalloonTip(15000, "Altıgeçit Lite", mesaj, ToolTipIcon.Warning);
    }

    internal void Ekle(string satir, bool hata)
    {
        // Yer açılırken önce olağan satırlar gider: eski ama önemli bir hata, bağlantı satırları yüzünden kaybolmasın.
        int silBas = 0, silBoy = 0;
        if (satirlar.Count == 300)
        {
            int i = Math.Max(0, satirlar.FindIndex(s => !s.Hata));
            if (tumu.Checked || hatalar.Checked && satirlar[i].Hata)
            {
                for (int j = 0; j < i; j++) silBas += satirlar[j].Satir.Length + 2;
                silBoy = satirlar[i].Satir.Length + 2;
                if (i == satirlar.Count - 1) silBas -= 2; // son satırın ardında satır sonu yok, öncekininki gider
            }
            satirlar.RemoveAt(i);
        }
        satir = satir.ReplaceLineEndings("\r\n");
        satirlar.Add((satir, hata));
        int adet = HataSayisiniGoster();
        if (hata && !hatalar.Checked)
        {
            // Açılışta veya tepsiden ilk gösterimde hata varsa doğrudan göster.
            // Kullanıcının seçtiği sekmeye sonraki hatalarda dokunma.
            if (!sekmeSecildi && (ilkDenetim || !Visible))
            {
                hatalar.Checked = true;
                return;
            }
            sonKonu = satir.Contains("Discord", StringComparison.OrdinalIgnoreCase) ? HataKonusu.Discord
                : satir.Contains("DNS", StringComparison.OrdinalIgnoreCase) ? HataKonusu.Dns
                : satir.Contains("proxy", StringComparison.OrdinalIgnoreCase) ? HataKonusu.Proxy
                : HataKonusu.Genel;
            HataEtiketi();
            hataBaglantisi.Visible = true;
        }
        bool ekle = tumu.Checked || hata && hatalar.Checked;
        if (!ekle && silBoy == 0) return;
        if (satirlar.Count == 1 || hatalar.Checked && adet == 1 && hata && silBoy == 0)
            Listele(); // İlk kayıt boş liste açıklamasını değiştirir.
        else
            GunlukEkle(ekle ? satir : null, silBas, silBoy);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern nint Mesaj(nint pencere, int ileti, nint w, nint l);

    void GunlukEkle(string? satir, int silBas, int silBoy)
    {
        const int IlkSatir = 0xCE, Kaydir = 0xB6; // EM_GETFIRSTVISIBLELINE, EM_LINESCROLL
        int Ust() => (int)Mesaj(gunluk.Handle, IlkSatir, 0, 0);
        int bas = gunluk.SelectionStart, son = bas + gunluk.SelectionLength;
        int ust = gunluk.GetFirstCharIndexFromLine(Ust());
        int alt = gunluk.GetCharIndexFromPosition(new Point(1, gunluk.ClientSize.Height - 1));
        bool izleSon = bas == son && gunluk.GetLineFromCharIndex(alt) == gunluk.GetLineFromCharIndex(gunluk.TextLength);
        // Eski hatalar korunabildiği için silinen kayıt ortada da olabilir.
        int Yeni(int i) => i - Math.Clamp(i - silBas, 0, silBoy);
        if (silBoy > 0)
        {
            gunluk.Select(silBas, silBoy);
            gunluk.SelectedText = "";
        }
        if (satir != null) gunluk.AppendText("\r\n" + satir);
        if (izleSon)
        {
            gunluk.Select(gunluk.TextLength, 0);
            gunluk.ScrollToCaret();
            return;
        }
        gunluk.Select(Yeni(bas), Yeni(son) - Yeni(bas));
        int hedef = gunluk.GetLineFromCharIndex(Yeni(Math.Max(0, ust)));
        Mesaj(gunluk.Handle, Kaydir, 0, hedef - Ust());
    }

    void Listele()
    {
        gunluk.AccessibleName = sonSekme?.Text ?? Dil.Sec("Kayıtlar", "Logs");
        gunlukAlani.Visible = PanelAcik && !ozet.Checked;
        taniDugmeleri.Visible = tani.Checked;
        if (tani.Checked)
        {
            TaniGoster(dnsDene: false);
            return;
        }
        GunlukBoyu(genis: false);
        gunluk.Clear();
        if (!PanelAcik || ozet.Checked) return;
        var secili = satirlar.Where(s => tumu.Checked || s.Hata).Select(s => s.Satir).ToArray();
        gunluk.AppendText(secili.Length > 0 ? string.Join(Environment.NewLine, secili) : tumu.Checked ? Dil.Sec("Henüz bağlantı yok.", "No connections yet.") : Dil.Sec("Hata yok.", "No errors."));
    }

    // Rapor süreçleri ve Discord'un ortamını okur, DNS'i deneyebilir: arka planda hazırlanır, pencere donmaz.
    async void TaniGoster(bool dnsDene)
    {
        if (dnsDene && !yenile.Enabled) return;
        int sira = ++taniSirasi, dilNo = dilSirasi;
        GunlukBoyu(genis: true);
        buyut.Enabled = false;
        gunluk.Text = dnsDene ? Dil.Sec("DNS sunucuları deneniyor...", "Testing DNS servers…") : Dil.Sec("Hazırlanıyor...", "Preparing…");
        bool yakalama = yakala.Checked;
        string metin;
        try
        {
            if (dnsDene)
            {
                yenile.Enabled = false;
                sonDns = null;
                try
                {
                    var sonuc = await Dns.Dene();
                    if (IsDisposed || dilNo != dilSirasi) return;
                    sonDns = sonuc;
                }
                finally { if (!yenile.IsDisposed) yenile.Enabled = true; }
            }
            string[]? dns = sonDns;
            bool paylasim = !ayrinti.Checked;
            metin = await Task.Run(() => Tani.Rapor(port, yakalama, dns, paylasim));
        }
        catch (Exception e) { metin = string.Format(Dil.Sec("Tanılama hazırlanamadı: {0}: {1}", "Could not prepare diagnostics. {0}: {1}"), e.GetType().Name, e.Message); } // pencere kapanmasın
        if (IsDisposed || !tani.Checked || dilNo != dilSirasi) return;
        if (sira == taniSirasi)
        {
            gunluk.Text = metin.ReplaceLineEndings("\r\n");
            buyut.Enabled = true;
        }
        else if (dnsDene) TaniGoster(dnsDene: false); // bu arada görünüm değişti: yeni DNS sonucu ona da yansısın
    }

    void GunlukBoyu(bool genis)
    {
        var boy = LogicalToDeviceUnits(genis ? new Size(466, 215) : new Size(466, 140));
        if (gunlukAlani.Size != boy) gunlukAlani.Size = boy;
        gunluk.Font = genis ? taniYazisi : Font;
    }

    void DurumBoyu() => panel.Ayarla(true, false);

    void RaporPenceresi()
    {
        var alan = Screen.FromControl(this).WorkingArea;
        using var form = new Form
        {
            Text = Dil.Sec("Tanılama · ", "Diagnostics · ") + (ayrinti.Checked ? Dil.Sec("Yerel ayrıntılar", "Local details") : Dil.Sec("Paylaşılabilir özet", "Shareable summary")),
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            Size = new Size(Math.Min(alan.Width, LogicalToDeviceUnits(870)), Math.Min(alan.Height, LogicalToDeviceUnits(650))),
            MinimumSize = LogicalToDeviceUnits(new Size(360, 230)), Icon = Icon
        };
        form.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            WordWrap = false, Font = taniYazisi, Text = gunluk.Text, BackColor = gunluk.BackColor,
            ForeColor = gunluk.ForeColor, AccessibleName = form.Text
        });
        form.ShowDialog(this);
    }

    void Goster()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void SetVisibleCore(bool gorunur)
    {
        if (simgedeBasla && gorunur) // ilk gösterimi atla: pencere hazır ama gizli kalsın
        {
            simgedeBasla = false;
            CreateHandle();
            tepsi.Visible = true;
            gorunur = false;
        }
        base.SetVisibleCore(gorunur);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        while (SistemProxy.Bildirimler.TryDequeue(out var mesaj)) Uyar(mesaj, false);
        Listele();
        panel.Ayarla(PanelAcik, false);
        tepsi.Visible = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized) Hide();
    }

    public bool OturumKapaniyor { get; private set; }
    bool elleAciliyor; // "Discord'u aç" sürüyor (hata penceresi dahil)

    // Kapatılan Discord'u yeniden açacak kod bu pencerenin mesaj döngüsünde çalışır. O bitmeden kapanırsa Discord kapalı kalır:
    // pencere gizlenir, iş ve varsa hata penceresi bitince kapanır. Windows kapanıyorsa beklenmez.
    // Başka programların yolladığı WM_CLOSE'u WinForms "Görev Yöneticisi" sayar: onda da beklenir.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || !Discord.Mesgul && !elleAciliyor || e.CloseReason == CloseReason.WindowsShutDown) return;
        e.Cancel = true;
        Hide();
        if (Discord.Kapaniyor) return;
        Discord.Kapaniyor = true;
        BitinceKapat();
    }

    async void BitinceKapat()
    {
        while (Discord.Mesgul || elleAciliyor) await Task.Delay(50);
        if (!IsDisposed) Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        OturumKapaniyor = e.CloseReason == CloseReason.WindowsShutDown;
        SistemProxy.KapanistaGeriAl(); // bilgisayar kapanırken de buraya gelinir
        tepsi.Dispose();
        base.OnFormClosed(e);
    }
}

// Yerel çerçeve ve düğmeler Windows'a ait. Tema geçişi dışında ayrı saat yok.
sealed class PencereBasligi
{
    const int ArkaPlan = 35, Yazi = 36, Varsayilan = -1;
    int? sonZemin, sonYazi;
    bool desteklenmiyor;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint pencere, int ozellik, ref int renk, int boy);

    public void Sifirla() { sonZemin = sonYazi = null; desteklenmiyor = false; }

    internal static Color Metin(Color renk)
    {
        static double Kanal(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        double l = .2126 * Kanal(renk.R / 255d) + .7152 * Kanal(renk.G / 255d) + .0722 * Kanal(renk.B / 255d);
        return l < .179 ? Color.White : l < .28 ? Color.Black : Color.FromArgb(14, 37, 44);
    }

    public void Uygula(nint pencere, Color renk)
    {
        if (desteklenmiyor || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        int zemin = SystemInformation.HighContrast ? Varsayilan : ColorTranslator.ToWin32(renk);
        if (zemin == sonZemin) return;
        int yazi = zemin == Varsayilan ? Varsayilan : ColorTranslator.ToWin32(Metin(renk));
        try
        {
            if (DwmSetWindowAttribute(pencere, ArkaPlan, ref zemin, sizeof(int)) < 0 ||
                (yazi != sonYazi && DwmSetWindowAttribute(pencere, Yazi, ref yazi, sizeof(int)) < 0))
            {
                desteklenmiyor = true;
                int sifir = Varsayilan;
                DwmSetWindowAttribute(pencere, ArkaPlan, ref sifir, sizeof(int));
                DwmSetWindowAttribute(pencere, Yazi, ref sifir, sizeof(int));
                return;
            }
            sonZemin = zemin;
            sonYazi = yazi;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        { desteklenmiyor = true; }
    }
}
