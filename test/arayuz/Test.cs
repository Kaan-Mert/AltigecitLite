// Gerçek WinForms pencereleri ayrı bir masaüstünde çalışır. Bu derlemede Clipboard
// çağrıları yalnızca bellekteki WinForms veri nesnesine gider.
global using Clipboard = DenemePanosu;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

static class DenemePanosu
{
    static readonly DataObject pano = new();
    public static void SetText(string metin) => pano.SetText(metin, TextDataFormat.UnicodeText);
    public static string GetText() => pano.GetText(TextDataFormat.UnicodeText);
}

static class WinInet
{
    public static (int Bayrak, string? Adres) Oku() => (5, "https://ornek-ozel.test/betik");
    public static void Yaz(int bayrak, string? adres) => throw new InvalidOperationException("Ayar yazılmamalı.");
}

static class ArayuzTesti
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint CreateDesktop(string ad, nint aygit, nint mod, uint bayrak, uint erisim, nint guvenlik);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetThreadDesktop(nint masaustu);
    static readonly string ad = "LiteTest" + Guid.NewGuid().ToString("N");

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        int sonuc = 1;
        var ui = new Thread(() =>
        {
            try
            {
                var masaustu = CreateDesktop(ad, 0, 0, 0, 0x1ff, 0);
                if (masaustu == 0 || !SetThreadDesktop(masaustu)) throw new Win32Exception(Marshal.GetLastWin32Error());

                Uygula();
                sonuc = 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); }
        }) { IsBackground = true };
        // STA başlangıcında COM gizli bir pencere oluşturabilir. Masaüstü seçilene kadar
        // OLE başlatma. Bu testin veri nesnesi Windows panosunu kullanmaz.
        ui.Start();
        if (!ui.Join(60000)) { Console.Error.WriteLine("Arayüz testi zaman aşımı."); return 1; }
        // Masaüstü bu tek kullanımlık test süreciyle kapanır.
        return sonuc;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern nint SendMessage(nint pencere, int mesaj, nint w, nint l);
    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string sinif, string baslik);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    static extern bool PostMessage(nint pencere, int mesaj, nint w, nint l);

    static IEnumerable<T> Bul<T>(Control kok) where T : Control =>
        kok.Controls.Cast<Control>().SelectMany(c => Bul<T>(c).Prepend(c as T).OfType<T>());
    static void Kontrol(string baslik, bool tamam)
    {
        Console.WriteLine((tamam ? "GEÇTİ " : "KALDI ") + "Arayüz: " + baslik);
        if (!tamam) throw new InvalidOperationException(baslik);
    }
    static bool Bekle(Func<bool> hazir)
    {
        var sure = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (hazir()) return true;
            Thread.Sleep(15);
        } while (sure.ElapsedMilliseconds < 4000);
        return false;
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern nint Kaydir(nint hwnd, int mesaj, nint x, nint y);

    [DllImport("gdi32.dll", EntryPoint = "GetGlyphIndicesW", CharSet = CharSet.Unicode)]
    static extern uint Glifler(nint dc, string metin, int adet, [Out] ushort[] glifler, uint bayrak);
    [DllImport("gdi32.dll")]
    static extern nint SelectObject(nint dc, nint nesne);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(nint nesne);

    static bool Turkce()
    {
        const string harfler = "İiIıĞğŞşÇçÖöÜüÂâÎîÛû";
        using var font = Manzara.AciklamaFontu();
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        var glifler = new ushort[harfler.Length];
        var h = font.ToHfont();
        var dc = g.GetHdc();
        var once = SelectObject(dc, h);
        try
        {
            return once != 0 && once != -1 && Glifler(dc, harfler, harfler.Length, glifler, 1) == harfler.Length
                && glifler.All(x => x is not (0 or 0xffff)) && glifler.Distinct().Count() == harfler.Length;
        }
        finally
        {
            SelectObject(dc, once);
            g.ReleaseHdc(dc);
            DeleteObject(h);
        }
    }

    // Gece ve sabah geçişinde art arda iki kare (30 ms) arasında yazının bulunduğu bölge en fazla ne kadar değişiyor? 0–255.
    static double EnSertGecis()
    {
        const System.Reflection.BindingFlags ozel = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using var m = new Manzara(false, "9 alan adı", Yonlendirme.Etkin);
        double enSert = 0;
        foreach (bool sabah in new[] { false, true })
        {
            typeof(Manzara).GetField("sabah", ozel)!.SetValue(m, sabah);
            int[]? once = null;
            for (float faz = .3f; faz < .72f; faz += 30f / 2600)
            {
                typeof(Manzara).GetField("faz", ozel)!.SetValue(m, faz);
                using var kare = new Bitmap(m.Width, m.Height);
                m.DrawToBitmap(kare, new Rectangle(Point.Empty, kare.Size));
                var simdi = new List<int>();
                for (int y = 0; y < 139; y += 3)
                    for (int x = 0; x < 300; x += 3) { var c = kare.GetPixel(x, y); simdi.AddRange([c.R, c.G, c.B]); }
                if (once != null) enSert = Math.Max(enSert, simdi.Zip(once, (a, b) => Math.Abs(a - b)).Average());
                once = [.. simdi];
            }
        }
        return enSert;
    }

    static void Uygula()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        ApplicationConfiguration.Initialize();
        // Uygulamada mesaj döngüsü sürekli çalışır. Burada her DoEvents'ten sonra bağlam kaldırılırdı ve animasyonun
        // kalan kareleri başka bir iş parçacığında çalışırdı (1.7.5).
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var kok = Directory.CreateTempSubdirectory("lite-arayuz-");
        try
        {
            Kayit.Klasor = Directory.CreateDirectory(Path.Combine(kok.FullName, "ayarlar")).FullName;
            Discord.Klasor = Path.Combine(kok.FullName, "Discord");
            Discord.ExeAdi = ad + ".exe";
            Discord.ElleProxy = () => (false, null, null);
            DiscordKaydi.GuncelleyiciYolu = Path.Combine(kok.FullName, "ornek.log");
            const string ozel = "kisisel-ornek.test";
            Istatistik.Kaydet(Istatistik.Al(ozel, "OzelProgram.exe"), s => s.Baglanti++);
            Kontrol("Windows dili ve güvenli varsayılan", !Dil.Belirle(null, "tr") && Dil.Belirle(null, "de") &&
                Dil.Belirle(null, "en") && Dil.Belirle("en", "tr") && !Dil.Belirle("tr", "en") && !Dil.Belirle("../en", "tr"));
            string tercih = Kayit.Yol("dil.txt");
            File.WriteAllText(tercih + ".tmp", "ilgisiz");
            Kontrol("dil tercihi yalnız iki bayt ve yabancı dosya korunur",
                Kayit.DilYaz(true) && Kayit.DilOku() == "en" && Kayit.DilYaz(false) && Kayit.DilOku() == "tr" &&
                File.ReadAllText(tercih + ".tmp") == "ilgisiz");
            Kontrol("geçersiz dil hiçbir kaynak yüklemez", new[] { "", "tr\n", "EN", "de", "ｅｎ", "..", "en.dll", new string('x', 65536) }
                .All(girdi => { File.WriteAllText(tercih, girdi); return Kayit.DilOku() == null; }));
            File.WriteAllText(tercih, "tr");
            using (var kilit = File.Open(tercih, FileMode.Open, FileAccess.Read, FileShare.Read))
                Kontrol("dil kaydı başarısızsa önceki tercih korunur", !Kayit.DilYaz(true) && Kayit.DilOku() == "tr");
            Kontrol("kaldırma dil tercihini temizler", Kayit.KaldirmadaTemizle().SequenceEqual(new[] { tercih + ".tmp" }) && !File.Exists(tercih));
            var siteler = Siteler.Oku();
            var kosullar = new Dictionary<string, string>[] {
                new() { ["ALL_PROXY"] = "http://127.0.0.1:8899" },
                new() { ["ALL_PROXY"] = "http://127.0.0.1:8899", ["NO_PROXY"] = "discord.com" },
                new() { ["REQUEST_METHOD"] = "GET" }
            };
            Discord.ProxyDurumu[] Kararlar() => kosullar.Select(o => Discord.Degerlendir(o, 8899).Durum).ToArray();
            var kararlar = Kararlar();
            var kaynak = new Istatistik.KaynakTuru(Istatistik.Tur.Ana);
            Istatistik.Sayaclar Say() => Istatistik.Al(Discord.GuncellemeAdresi, new Istatistik.KaynakBilgisi(kaynak.Etiket, kaynak, 1234, null));
            var sayac = Say();
            using var ana = new Pencere(8899, false, true, siteler.Bilgi, () => siteler.Bilgi);
            ana.Show();
            Application.DoEvents();
            Kontrol("alt satırın Türkçe işaretleri ve noktalı noktasız harfleri ayrı", Turkce());
            double sert = EnSertGecis();
            Kontrol($"gece ve sabah geçişinde ani kararma yok\t(en sert kare geçişi {sert:0.0})", sert is > 0 and < 10);
            Kontrol("bilinmeyen ekran hızı ve üst sınır", KareSaati.Sinirla(0) == 60 && KareSaati.Sinirla(1) == 60 &&
                KareSaati.Sinirla(360) == 240 && KareSaati.Frekans(ana) is >= 24 and <= 240);
            Kontrol("kare takvimi gecikince eski kareleri atlar", new[] { 60, 75, 120, 144, 165, 240 }.All(hz =>
            {
                double aralik = 1000.0 / hz;
                return KareSaati.Sinirla(hz) == hz && Math.Abs(KareSaati.Sonraki(4.25 * aralik, hz) - 5 * aralik) < 1e-6 &&
                    Math.Abs(KareSaati.Sonraki(7 * aralik, hz) - 8 * aralik) < 1e-6;
            }));
            var panel = Bul<AyrintiPaneli>(ana).Single();
            var acKapat = Bul<LiteDugme>(ana).Single(x => x.Name == "ayrac");
            var kapaliBoy = ana.ClientSize;
            int ilkY = acKapat.PointToScreen(Point.Empty).Y;
            int arayuz = Environment.CurrentManagedThreadId, cizilen = 0, disarida = 0;
            var boyDegistir = panel.BoyDegistir!;
            panel.BoyDegistir = boy => { cizilen++; if (Environment.CurrentManagedThreadId != arayuz) disarida++; boyDegistir(boy); };
            acKapat.PerformClick();
            Kontrol("açılışta boşluk panelle birlikte gelir", Bekle(() => acKapat.Aciklik == 1) &&
                panel.Visible && panel.Margin == Padding.Empty && panel.Height > 0 &&
                ana.ClientSize.Height == kapaliBoy.Height + panel.Height &&
                acKapat.PointToScreen(Point.Empty).Y == ilkY + panel.Height);
            Kontrol("animasyon kareleri arayüz iş parçacığında çizilir", disarida == 0 && (cizilen > 0 || !Manzara.HareketAcik()));
            int acikBoy = panel.Height;
            acKapat.PerformClick();
            acKapat.PerformClick();
            acKapat.PerformClick();
            Kontrol("hızlı yön değiştirmede son tık ve kapalı yükseklik korunur",
                Bekle(() => !panel.Visible) && ana.ClientSize == kapaliBoy && acKapat.Aciklik == 0);
            int kez = 0;
            panel.SaatAc = () => { kez++; return new Microsoft.Win32.SafeHandles.SafeWaitHandle(0, false); };
            acKapat.PerformClick();
            Kontrol("hassas sayaç olmadan animasyon tamamlanır", Bekle(() => acKapat.Aciklik == 1) &&
                panel.Height == acikBoy && (!Manzara.HareketAcik() || kez == 1));
            panel.SaatAc = KareSaati.Ac;
            acKapat.PerformClick();
            panel.Ayarla(false, false);
            Kontrol("hareket kapalıysa kapanış anında tamamlanır", !panel.Visible && ana.ClientSize == kapaliBoy);
            var sekme = Bul<RadioButton>(ana).Single(x => x.Name == "tani");
            Bul<Button>(ana).Single(x => x.Name == "ayrac").PerformClick();
            sekme.PerformClick();
            Kontrol("sekme değişiminden sonra panel ve alt çubuk hizalı kalır", Bekle(() => acKapat.Aciklik == 1 && panel.Height > acikBoy) &&
                ana.ClientSize.Height == kapaliBoy.Height + panel.Height && acKapat.PointToScreen(Point.Empty).Y == ilkY + panel.Height);
            var detay = Bul<CheckBox>(ana).Single(x => x.Name == "ayrinti");
            var dugme = Bul<Button>(ana).Single(x => x.Name == "kopyala");
            var ekran = Bul<TextBox>(ana).Single(x => x.Name == "gunluk");
            Kontrol("günlük klavye sırasındadır ve seçilen sekmenin adını taşır", ekran.TabStop && ekran.AccessibleName == "Tanılama");
            Kontrol("tanılama denetimlerinin Türkçe adları erişilebilir", sekme.Text == "Tanılama" &&
                dugme.AccessibilityObject.Name == "Panoya kopyala" && detay.AccessibilityObject.Name == detay.Text &&
                detay.Text.StartsWith("Ayrıntılar") && ekran.AccessibilityObject.Name == sekme.Text);
            foreach (bool acik in new[] { true, false })
            {
                detay.Checked = acik;
                bool gorunum = Bekle(() => dugme.Visible && ekran.Text.Contains("TANILAMA") && ekran.Text.Contains(ozel) == acik);

                Clipboard.SetText("bekleniyor");
                dugme.PerformClick();
                bool kopyalandi = Bekle(() => Clipboard.GetText().Contains("TANILAMA"));
                string metin = Clipboard.GetText();
                Kontrol(acik ? "kaynak kimliği yalnız yerel ayrıntıda görünür" : "özet görünümünde kaynak kimliği yok",
                    gorunum && ekran.Text.Contains("123456abcdef") == acik &&
                    !metin.Contains("123456abcdef") && !metin.Contains("Kaynak kimliği"));
                Kontrol(acik ? "yerel ayrıntılar açıkken panoya yalnızca özet gider" : "yerel ayrıntılar kapalıyken panoya yalnızca özet gider",
                    gorunum && kopyalandi && !metin.Contains(ozel) && !metin.Contains("OzelProgram") &&
                    !metin.Contains("ornek-ozel.test") && !metin.Contains("AYRINTILI"));
            }
            Kontrol("kopyalama onayı geçicidir", dugme.Text == "Kopyalandı" && Bekle(() => dugme.Text == "Panoya kopyala"));
            var dil = Bul<Button>(ana).Single(x => x.Name == "dil");
            var gok = Bul<Manzara>(ana).Single();
            var pencere = ana.Handle;
            var yardimci = new Istatistik.KaynakBilgisi("ornek-tur", new(Istatistik.Tur.Yardimci, true), 321, null);
            var ilkYardimci = Istatistik.Al(Discord.GuncellemeAdresi, yardimci);
            Istatistik.Kaydet(ilkYardimci, say => { say.Baglanti++; say.Basarisiz++; say.SonSorun = new("örnek neden", "sample reason"); });
            var dnsDugmesi = Bul<Button>(ana).Single(x => x.Text == "Yenile (DNS'i de dene)");
            var bekleyen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int istek = 0;
            Dns.Getir = _ => { istek++; return bekleyen.Task; };
            dnsDugmesi.PerformClick();
            dnsDugmesi.PerformClick();
            Kontrol("aynı anda tek DNS yenilemesi başlar", !dnsDugmesi.Enabled && istek == 2);
            bekleyen.SetException(new TaskCanceledException("kisisel-ornek.test"));
            Kontrol("DNS testinden sonra yenileme yeniden açılır",
                Bekle(() => dnsDugmesi.Enabled && ekran.Text.Contains("4 sn içinde cevap vermedi")));
            detay.Checked = true;
            dil.PerformClick();
            Kontrol("İngilizceye geçince açık sekme ve pencere korunur", Bekle(() => ekran.Text.Contains("DIAGNOSTICS") &&
                ekran.Text.Contains(ozel)) && ana.Handle == pencere && sekme.Checked && sekme.Text == "Diagnostics" &&
                detay.Checked && dil.AccessibleName == "Türkçeye geç" && gok.AccessibleName!.Contains("Built-in list"));
            Kontrol("dil değişikliği bağlantı kararını etkilemez", Kararlar().SequenceEqual(kararlar) &&
                kararlar is [Discord.ProxyDurumu.Uygun, Discord.ProxyDurumu.Istisna, Discord.ProxyDurumu.IstekOrtami]);
            Kontrol("dil değişikliği sayaçları bölmez", Say().Ana == sayac.Ana && Say().Surec == sayac.Surec);
            Kontrol("İngilizce tekil ve çoğul", Dil.AlanSayisi(1) == "1 domain" && Dil.AlanSayisi(2) == "2 domains");
            Kontrol("dil düğmesi çakışmaz", dil.Parent!.Controls.Cast<Control>().All(c => c == dil || !c.Bounds.IntersectsWith(dil.Bounds)));
            var ikinciYardimci = Istatistik.Al(Discord.GuncellemeAdresi, yardimci);
            Kontrol("yardımcı süreç adı değişir ve iki sayaç da korunur",
                yardimci.Ad == "Discord (Phoenix) ornek-tur process" && ikinciYardimci.Ana == ilkYardimci.Ana &&
                ikinciYardimci.Surec == ilkYardimci.Surec);
            Kontrol("önceki DNS ve bağlantı hataları yeni dilde görünür",
                ekran.Text.Contains("no response within 4 s") && ekran.Text.Contains("sample reason") &&
                !ekran.Text.Contains("örnek neden") && !ekran.Text.Contains("4 sn içinde cevap vermedi"));
            var dugmeBoyu = dugme.Size;
            Clipboard.SetText("wait");
            dugme.PerformClick();
            Kontrol("İngilizce kopyada da kişisel alanlar yok", Bekle(() => Clipboard.GetText().Contains("DIAGNOSTICS") && dugme.Text == "Copied") &&
                !new[] { ozel, "OzelProgram", "ornek-ozel.test", "123456abcdef", "LOCAL DETAILS" }.Any(Clipboard.GetText().Contains));
            Kontrol("kopyalandı etiketi yerleşimi ve dil gizliliğini korur",
                dugme.Size == dugmeBoyu && Clipboard.GetText().Contains("no response within 4 s") &&
                !Clipboard.GetText().Contains("ornek-tur") && !Clipboard.GetText().Contains("örnek neden"));
            // 1.7.5: odak çerçevesi pencerenin renginde çiziliyordu, dolu düğmelerde klavye odağı görünmüyordu.
            foreach (var (ad, zemin, dugmeRengi) in new[] { ("gündüz", Color.FromArgb(253, 253, 251), Color.FromArgb(7, 104, 83)), ("gece", Color.FromArgb(21, 35, 44), Color.FromArgb(139, 220, 194)) })
            {
                using var tutan = new Panel { BackColor = zemin, Size = new Size(200, 60) };
                var dolu = new LiteDugme { Size = new Size(160, 40), BackColor = dugmeRengi, ForeColor = zemin, Simge = Isaret.Ac };
                tutan.Controls.Add(dolu);
                var boya = new Tepki(dolu);
                using Bitmap odaksiz = new(160, 40), odakli = new(160, 40);
                foreach (var (kare, odak) in new[] { (odaksiz, false), (odakli, true) })
                    using (var g = Graphics.FromImage(kare)) boya.Ciz(g, Isaret.Ac, true, false, 0, odak);
                int gorunen = Enumerable.Range(20, 120).Count(x => Enumerable.Range(2, 6).Any(y =>
                    Math.Abs(odaksiz.GetPixel(x, y).GetBrightness() - odakli.GetPixel(x, y).GetBrightness()) > .3f));
                Kontrol($"dolu düğmede klavye odağı görünür ({ad})", gorunen > 100);
            }
            // 1.7.5: kurulum penceresi X ve Esc ile kapanmıyordu, kullanıcı kurmaya ya da çalıştırmaya zorlanıyordu.
            foreach (bool yenileme in new[] { false, true })
            {
                var (soru, kurDugmesi, gecDugmesi) = Kurulum.Soru(yenileme, true);
                int vurus = 0;
                using var kapatan = new System.Windows.Forms.Timer { Interval = 150 };
                kapatan.Tick += (_, _) => { if (++vurus < 8) PostMessage(soru.BoundDialog!.Handle, 0x10, 0, 0); else gecDugmesi.PerformClick(); };
                soru.Created += (_, _) => kapatan.Start();
                var yanit = TaskDialog.ShowDialog(soru);
                kapatan.Stop();
                Kontrol(yenileme ? "güncelleme penceresi X ile kapanır, düğmesi Update yazar" : "kurulum penceresi X ile kapanır",
                    yanit == TaskDialogButton.Cancel && yanit != kurDugmesi && yanit != gecDugmesi && kurDugmesi.Text == (yenileme ? "Update" : "Install"));
            }
            var alanSiniri = Manzara.TemaAlani(new Size(510, 139), true);
            using (var font = Manzara.AciklamaFontu())
                Kontrol("yüksek karşıtlıkta tüm tema metinleri tıklama alanına sığar",
                    new[] { "Switch to night", "Switch to day", "Gündüze geç", "Geceye geç" }.All(ad =>
                        TextRenderer.MeasureText(ad, font).Width + 12 <= alanSiniri.Width));
            using (var editor = new ListePenceresi(ana, false, new Siteler.Taslak(Path.Combine(kok.FullName, "en.txt"))))
            {
                editor.Show();
                Kontrol("İngilizce liste ve erişilebilir düğmeler", editor.Text == "Site list" &&
                    Bul<Button>(editor).Single(x => x.Name == "kaydet").AccessibilityObject.Name == "Save" &&
                    Bul<Button>(editor).Single(x => x.Name == "vazgec").Text == "Cancel");
                editor.Close();
            }
            dil.PerformClick();
            Kontrol("Türkçeye dönüşte metin ve özet yenilenir", Bekle(() => ekran.Text.Contains("TANILAMA")) &&
                dugme.Text == "Panoya kopyala" && sekme.Text == "Tanılama" && gok.AccessibleName!.Contains("Gömülü liste"));
            detay.Checked = false;
            gok.Tema(false);
            gok.Bitir();
            var gunduz = gok.GokRenkleri().Ust;
            gok.Tema(true);
            gok.Bitir();
            var gece = gok.GokRenkleri().Ust;
            Kontrol("yerel başlık gökyüzü ve metin karşıtlığı", gunduz.R == 198 && gece.R < 40 &&
                PencereBasligi.Metin(gunduz).GetBrightness() < .3 && PencereBasligi.Metin(gece) == Color.White &&
                ana.FormBorderStyle == FormBorderStyle.FixedSingle && !ana.MaximizeBox);
            gok.Tema(false);
            gok.Bitir();
            Bul<RadioButton>(ana).Single(x => x.Name == "tumu").PerformClick();
            ana.Ekle("Kalıcı hata", true);
            for (int i = 1; i <= 299; i++) ana.Ekle($"Satır {i:D3}", false);
            Kontrol("günlük son satırı takip eder", ekran.Lines.Length == 300 && ekran.SelectionStart == ekran.TextLength);
            ekran.Select(ekran.Text.IndexOf("Satır 124", StringComparison.Ordinal), 9);
            ekran.ScrollToCaret();
            string Ust() => ekran.Lines[ekran.GetLineFromCharIndex(ekran.GetCharIndexFromPosition(new Point(4, 4)))];
            string ust = Ust();
            ana.Ekle("Yeni", false);
            Kontrol("günlük ortadan kayıt atarken seçimi ve kaydırmayı korur", ekran.SelectedText == "Satır 124" &&
                Ust() == ust && ekran.Lines is ["Kalıcı hata", "Satır 002", .., "Yeni"]);
            ekran.Select(ekran.TextLength, 0);
            ekran.ScrollToCaret();
            Kaydir(ekran.Handle, 0xB6, 0, -25);
            string yukari = Ust();
            ana.Ekle("En son", false);
            Kontrol("günlük seçim olmadan yukarı kaydırıldığında sona atlamaz", Ust() == yukari);
            Bul<RadioButton>(ana).Single(x => x.Name == "hatalar").PerformClick();
            ekran.Select(0, 6);
            ana.Ekle("İkinci hata", true);
            Kontrol("hata süzgeci seçimle birlikte korunur", ekran.SelectedText == "Kalıcı" &&
                ekran.Lines is ["Kalıcı hata", "İkinci hata"]);
            Bul<RadioButton>(ana).Single(x => x.Name == "tumu").PerformClick();
            for (int i = 0; i < 300; i++) ana.Ekle($"Hata {i:D3}", true);
            ana.Ekle("Sıradan 1", false);
            ana.Ekle("Sıradan 2", false);
            Kontrol("günlük son satırı atarken boş satır bırakmaz", ekran.Lines.Length == 300 && ekran.Lines.All(x => x.Length > 0) &&
                ekran.Lines is [.., "Sıradan 2"]);
            string yol = Path.Combine(kok.FullName, "liste.txt");
            using (var liste = new ListePenceresi(ana, false, new Siteler.Taslak(yol)))
            {
                liste.Show();
                var kutu = Bul<TextBox>(liste).Single(x => x.Name == "alanlar");
                var kaydet = Bul<Button>(liste).Single(x => x.Name == "kaydet");
                Kontrol("gömülü liste açılışta değişmemiş", !kaydet.Enabled && kutu.Lines.SequenceEqual(Siteler.Varsayilan));
                var konum = Bul<TextBox>(liste).Single(x => x.Name == "konum");
                Kontrol("liste yolu okunabilir ve değiştirilemez", konum.ReadOnly && konum.TabStop &&
                    konum.Text == yol && konum.AccessibilityObject.Name == "Özel liste dosyasının konumu" &&
                    kutu.AccessibilityObject.Name == "Alan adları" && kaydet.AccessibilityObject.Name == "Kaydet");
                kutu.Text = "";
                Kontrol("boş liste kaydedilemez", !kaydet.Enabled);
                kutu.Text = "example.org\r\ntekad";
                Kontrol("hatalı satır kaydı engeller", !kaydet.Enabled && Bul<Label>(liste).Any(x => x.Text.Contains("2. satır")));
                kutu.Text = "*";
                Kontrol("yıldızın kapsamı kayıttan önce görünür", Bul<Label>(liste).Any(x => x.Text.Contains("tüm uygun")) && !File.Exists(yol));
                kutu.Text = "example.org\r\nEXAMPLE.ORG";
                Kontrol("tekrar sayısı gösterilir", kaydet.Enabled && Bul<Label>(liste).Any(x => x.Text.Contains("1 tekrar")));
                kutu.Text = "example.org\r\nexample.net";
                kaydet.PerformClick();
                Kontrol("Kaydet doğru dosyaya yazar", liste.DialogResult == DialogResult.OK &&
                    File.ReadAllText(yol) == kutu.Text && Directory.GetFiles(kok.FullName, "*.tmp").Length == 0);
                liste.Close();
            }
            ana.BackColor = Color.White;
            ana.ForeColor = Color.Black;
            using (var liste = new ListePenceresi(ana, true, new Siteler.Taslak(yol)))
            {
                liste.Show();
                var kutu = Bul<TextBox>(liste).Single(x => x.Name == "alanlar");
                Kontrol("özel liste gece görünümünde yeniden açılır", kutu.Text == "example.org\r\nexample.net");
                Kontrol("geçiş ortasında açılan düzenleyici hedef temayı kullanır", SystemInformation.HighContrast ?
                    kutu.ForeColor == SystemColors.WindowText : kutu.BackColor.GetBrightness() < .4f &&
                    kutu.ForeColor.GetBrightness() > .7f && liste.BackColor.GetBrightness() < .4f);
                kutu.Text = "vazgec.test";
                Bul<Button>(liste).Single(x => x.Name == "vazgec").PerformClick();
                Kontrol("Vazgeç özel listeyi korur", liste.DialogResult == DialogResult.Cancel &&
                    File.ReadAllText(yol) == "example.org\r\nexample.net");
                liste.Close();
            }
            foreach (float oran in new[] { 1.5f, 2f })
            {
                using var liste = new ListePenceresi(ana, false, new Siteler.Taslak(yol));
                liste.Show();
                liste.Scale(new SizeF(oran, oran));
                Application.DoEvents();
                var kaydet = Bul<Button>(liste).Single(x => x.Name == "kaydet");
                var alan = Bul<TextBox>(liste).Single(x => x.Name == "alanlar");
                var konum = Bul<TextBox>(liste).Single(x => x.Name == "konum");
                var cerceve = liste.RectangleToScreen(liste.ClientRectangle);
                Rectangle Yer(Control c) => c.RectangleToScreen(c.ClientRectangle);
                Kontrol(oran < 2 ? "liste yerleşimi yüzde 150" : "liste yerleşimi yüzde 200",
                    cerceve.Contains(Yer(kaydet)) && cerceve.Contains(Yer(konum)) && Yer(alan).Height > 50 &&
                    Yer(konum).Bottom <= Yer(alan).Top && Yer(alan).Bottom <= Yer(kaydet).Top);
                liste.Close();
            }
            panel.Ayarla(false, true);
            ana.Close();
            Application.DoEvents();
            Kontrol("geçiş sürerken pencere güvenle kapanır", panel.IsDisposed);
            // 1.7.6: Discord'u yeniden açacak kod pencerenin döngüsünde çalışır. O bitmeden kapanırsa Discord kapalı kalıyordu.
            // Çarpı (WM_SYSCOMMAND) ile başka programların ve Görev Yöneticisi'nin yolladığı WM_CLOSE'u WinForms ayrı nedenler sayar.
            foreach (var (kapatma, mesaj, ek) in new[] { ("çarpı", 0x112, 0xF060), ("WM_CLOSE", 0x10, 0), ("oturum", 0, 0) })
            {
                using var kapanan = new Pencere(8899, false, true, siteler.Bilgi, () => siteler.Bilgi);
                var mesgul = typeof(Discord).GetProperty(nameof(Discord.Mesgul))!;
                CloseReason? neden = null;
                kapanan.FormClosing += (_, e) => neden ??= e.CloseReason;
                kapanan.Show();
                mesgul.SetValue(null, true);
                if (mesaj == 0)
                {
                    bool izin = SendMessage(kapanan.Handle, 0x11, 0, 0) != 0; // WM_QUERYENDSESSION
                    mesgul.SetValue(null, false);
                    Kontrol("bekleyen yeniden başlatma Windows'un kapanmasını engellemez", izin && !Discord.Kapaniyor);
                    continue;
                }
                SendMessage(kapanan.Handle, mesaj, ek, 0);
                Application.DoEvents();
                bool bekledi = !kapanan.IsDisposed && !kapanan.Visible && Discord.Kapaniyor;
                mesgul.SetValue(null, false);
                Kontrol($"Discord yeniden başlatılırken pencere bitmesini bekleyip kapanır ({kapatma})\t({neden})", bekledi && Bekle(() => kapanan.IsDisposed));
                Discord.Kapaniyor = false;
            }
            // 1.7.7: "Discord'u aç" hatasının penceresi açıkken kapatılan Lite, o pencereye basılmasını beklemesin.
            using (var hatali = new Pencere(8899, false, true, siteler.Bilgi, () => siteler.Bilgi))
            {
                hatali.Show();
                var acDugmesi = Bul<Button>(hatali).Single(x => x.Text == "Discord'u aç");
                acDugmesi.Enabled = true; // deneme penceresinde YenidenBaslat hemen hata verir
                int adim = 0;
                bool kapandi = false, kutuVardi = false;
                using var saat = new System.Windows.Forms.Timer { Interval = 200 };
                saat.Tick += (_, _) =>
                {
                    nint kutu = FindWindow("#32770", "Altıgeçit Lite");
                    if (adim == 0) { if (kutu == 0) return; kutuVardi = true; hatali.Close(); }
                    if (++adim == 3) { kapandi = hatali.IsDisposed; if (kutu != 0) PostMessage(kutu, 0x10, 0, 0); saat.Stop(); }
                };
                saat.Start();
                acDugmesi.PerformClick();
                Bekle(() => adim >= 3);
                Bekle(() => hatali.IsDisposed);
                Discord.Kapaniyor = false;
                Kontrol("hata penceresi açıkken kapatılan Lite beklemeden kapanır", kutuVardi && kapandi);
            }
            Dil.Ingilizce = true;
            foreach (float oran in new[] { 1.5f, 2f })
            {
                using var ingilizce = new Pencere(8899, false, true, siteler.Bilgi, () => siteler.Bilgi);
                ingilizce.Show();
                ingilizce.Scale(new SizeF(oran, oran));
                Application.DoEvents();
                var secim = Bul<Button>(ingilizce).Single(x => x.Name == "dil");
                var alt = secim.Parent!;
                var dugmeler = alt.Controls.Cast<Control>().OrderBy(x => x.Left).ToArray();
                Kontrol(oran < 2 ? "İngilizce açılış ve alt satır yüzde 150" : "İngilizce açılış ve alt satır yüzde 200",
                    secim.Text == "Türkçe" && secim.TabStop && secim.AccessibilityObject.Name == "Türkçeye geç" &&
                    dugmeler.Length == 3 && dugmeler[0].Text == "Details" && dugmeler[2].Text == "Connection help" &&
                    dugmeler[0].Right <= secim.Left && secim.Right <= dugmeler[2].Left &&
                    dugmeler.All(b => alt.ClientRectangle.Contains(b.Bounds)));
                Bul<Button>(ingilizce).Single(x => x.Name == "ayrac").PerformClick();
                ingilizce.Ekle("DNS test", true);
                var baglanti = Bul<Button>(ingilizce).Single(b => b.Text.StartsWith("DNS warning"));
                secim.PerformClick();
                Kontrol(oran < 2 ? "uyarı konusu dil değişiminde yüzde 150" : "uyarı konusu dil değişiminde yüzde 200",
                    baglanti.Text.StartsWith("DNS uyarısı") && baglanti.Visible);
                secim.PerformClick();
                ingilizce.Close();
            }
            Dil.Ingilizce = false;
            // Kapanan pencerenin yarıda kalan karesi bu iş parçacığına döner: bitmeden çıkma.
            var kalan = Stopwatch.StartNew();
            Bekle(() => kalan.ElapsedMilliseconds > 200);
        }
        finally { kok.Delete(recursive: true); }
    }
}
