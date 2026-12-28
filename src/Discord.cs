// Discord'u Altıgeçit Lite üzerinden açar ve izler.
//
// Neden gerekli: Discord'un güncelleyicisi (updater.node: reqwest 0.12.28, hyper-util 0.1.21) Windows'un PAC ayarına bakmaz.
// hyper-util'in kaynağına göre https için sırayla HTTPS_PROXY'ye, o boşsa Windows'un elle girilen proxy'sine (ProxyEnable/ProxyServer),
// o da yoksa ALL_PROXY'ye bakar. NO_PROXY'deki adresler için proxy kullanmaz; NO_PROXY boşsa ve elle proxy açıksa Windows'un
// istisna listesini (ProxyOverride) kullanır. REQUEST_METHOD tanımlıysa bütün proxy ayarlarını yok sayar.
// Bu yüzden Discord HTTPS_PROXY ve ALL_PROXY ile başlatılır. Bazı Discord sürümleri açılıştan hemen
// sonra HTTPS_PROXY'yi sildiği için ikisi birlikte verilir. Değişkenler sisteme yazılmaz, yalnızca buradan açılan Discord'a verilir.
//
// İki yapı: klasik Discord (app-1.0.x, Electron) ve Discord'un arka planda indirdiği Phoenix (phoenix-2.0.x). Yeniden
// açarken çalışan Discord'un yapısı korunur; hangisinin açılacağı belli değilse hiçbir şey kapatılmaz. Phoenix'in ağ davranışı ve
// doğrudan açılabilmesi henüz gerçek Phoenix'le ölçülmedi.
//
// Güvenlik: Yalnızca bu Windows oturumunda, bu kullanıcının, Discord klasöründen çalışan Discord.exe'leri kapatılır. Açılış zamanı
// okunamayan süreç "yeni açılmış" sayılmaz. Kapatmadan hemen önce aynı süreç olduğu (yol ve açılış zamanı) yeniden doğrulanır.
// Discord'un güncelleme başlatıcısı (updater_bootstrap.exe) ve güncelleme sürerken Discord hiçbir zaman kapatılmaz.

using System.Diagnostics;
using System.Net;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class Discord
{
    // Testler değiştirir.
    public static string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
    public static string ExeAdi = "Discord.exe";
    public static TimeSpan YeniSinir = TimeSpan.FromSeconds(10); // bundan yeni süreçler "kendi ikonundan yeni açıldı" sayılır
    public static TimeSpan Bekleme = TimeSpan.FromSeconds(15); // yeniden başlattıktan sonra: Discord kendini yeniden başlatırsa döngüye girmesin
    public static TimeSpan KontrolSuresi = TimeSpan.FromSeconds(8); // açtıktan bu kadar sonra ne olduğuna bakılır
    public static TimeSpan KapatmaSuresi = TimeSpan.FromSeconds(10); // bütün süreçlerin kapanması için toplam süre
    public static TimeSpan GuncellemeTazeligi = TimeSpan.FromMinutes(10); // bundan eski güncelleme izi "sürüyor" sayılmaz
    public static Func<IReadOnlySet<int>, bool?> UdpDenetimi = Surec.UdpVar;
    public static Func<(bool Acik, string? Sunucu, string? Istisnalar)> ElleProxy = WindowsElleProxy;
    public static string[] Siteler = []; // NO_PROXY süzgeci için; Program ayarlar
    // Hatırlanan Discord bu kadar süre görülmediyse (bilgisayar uyumuş) unutulur. Açılış yoğunluğunda pencerenin takılması bundan kısa.
    public static TimeSpan HatirlamaOmru = TimeSpan.FromSeconds(30);
    // UDP soketi ancak bu süre boyunca her bakışta görülürse görüşme sayılır. Discord'un ağ süreci açılışta, görüşme yokken de
    // UDP soketleri açıp hemen kapatıyor (gerçek Discord'da ölçülen: 16–206 ms).
    public static TimeSpan UdpSuresi = TimeSpan.FromSeconds(3);
    public static TimeSpan DonguSuresi = TimeSpan.FromMinutes(3); // bu süre içinde en fazla 3 otomatik yeniden başlatma
    public static volatile bool OtomatikIzleme = true;
    public static bool Etkin = true; // false: deneme kopyası (--sistemsiz); Discord hiçbir zaman kapatılıp açılmaz
    // Başlatıcı günlüğü bundan eskiyse son seçimi, Discord kapalıyken hangi yapının açılacağına karar vermekte kullanılmaz.
    // Günlüğün satırlarında zaman yok: bilinen tek zaman dosyanın son değişme zamanı, seçimin kendi tarihi bilinmiyor.
    public static TimeSpan BaslaticiTazeligi = TimeSpan.FromDays(30);

    // Güncelleyicinin bağlandığı adres: NO_PROXY bu ada göre değerlendirilir.
    public const string GuncellemeAdresi = "updates.discord.com";
    // Ortam değişkenlerinden yalnızca bunlar okunur; gerisi hiç tutulmaz.
    public static readonly string[] ProxyDegiskenleri = ["HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "REQUEST_METHOD"];

    public static string YoneticiUyarisi => Dil.Sec("Discord yönetici olarak çalışıyor, Altıgeçit Lite onu yeniden başlatamıyor. ", "Discord is running as administrator. Altıgeçit Lite cannot restart it. ") +
        Dil.Sec("Discord'dan tamamen çık (saatin yanındaki Discord simgesine sağ tık > Discord'dan çık). Discord kısayolunun ", "Quit Discord completely (right-click its tray icon and choose Quit Discord). ") +
        Dil.Sec("Özellikler'inde \"Bu programı yönetici olarak çalıştır\" işaretliyse kaldır, sonra Discord'u tekrar aç.", "In the Discord shortcut properties, clear “Run this program as an administrator” if selected. Then open Discord again.");
    internal static string TaniYardimi => Dil.Sec("Tanılama'daki özeti gözden geçir. Herkese açık kayda sadece sürüm, hata türü ve tekrar adımlarını yaz.", "Review the summary in Diagnostics. In a public report, include only the version, error type and steps to reproduce.");
    static string YineOlursa => Dil.Sec("Yine olursa ", "If this happens again: ") + TaniYardimi;
    static string AyarsizUyarisi => Dil.Sec("Discord, Altıgeçit Lite'ın ayarını almadan çalışıyor (Altıgeçit Lite'tan önce ya da başka bir yoldan açılmış). ", "Discord is running without Lite’s settings. It may have started before Lite or through another launcher. ") +
        Dil.Sec("Güncelleme ekranında takılırsa \"Discord'u aç\" düğmesine bas.", "If the update stalls, select “Open Discord”.");

    public static event Action<string, bool>? Uyari; // (mesaj, bildirim de gösterilsin mi)
    public static event Action<string>? Bilgi; // Tümü sekmesine

    public enum Yapi { Klasik, Phoenix }

    public sealed record Surecim(int Pid, int Ust, string? Yol, DateTime? Baslama, bool? Yonetici)
    {
        public bool Bizim => Yol != null && Path.GetFileName(Yol).Equals(ExeAdi, StringComparison.OrdinalIgnoreCase)
            && (Aile != null || Yol.Equals(Path.Combine(Kok, ExeAdi), StringComparison.OrdinalIgnoreCase));
        public Yapi? Aile => Yol == null ? null : Discord.Aile(Yol);
        public string Yer => Yol == null ? Dil.Sec("bilinmiyor", "unknown") : Kisalt(Path.GetDirectoryName(Yol)!);
    }

    public sealed record Hedef(string? Exe, string Aciklama); // Exe null: hangi Discord'un açılacağı belli değil

    static readonly int oturum = Process.GetCurrentProcess().SessionId;
    static readonly SecurityIdentifier? ben = WindowsIdentity.GetCurrent().User;
    static readonly DateTime acilis = DateTime.Now;
    static DateTime sonBaslatma = DateTime.MinValue, sonDenetim = DateTime.MinValue;
    static DateTime? kontrolZamani;
    static Process? bizim; // Altıgeçit Lite'ın son açtığı Discord
    static readonly HashSet<(int, DateTime?)> dokunulamayan = [], degerlendirilen = [];
    static string? sonErteleme;
    // Yeni açıldığı görülen ve henüz ele alınmayan Discord: süreçleri (PID, açılış), bilgisayar açılışından mı olduğu, son görüldüğü an.
    static readonly Dictionary<int, DateTime> taninan = [];
    static bool taninanAcilis;
    static DateTime hatirlamaZamani;
    // Hatırlanan Discord için art arda gelen geçici engeller: UDP soketi ve değişen süreçler. Başka bir sonuç sayacı sıfırlar.
    const int EnAzBakis = 3;
    static DateTime udpIlk;
    static int udpSayisi, degisenSayisi;
    public static readonly List<DateTime> Otomatikler = []; // son otomatik yeniden başlatmalar

    public static bool Mesgul { get; private set; } // yeniden başlatma sürüyor
    public static volatile bool Kapaniyor; // Lite, süren yeniden başlatma bitince kapanacak

    static string Kok => Path.TrimEndingDirectorySeparator(Path.GetFullPath(Klasor));

    public static bool IcindeMi(string yol) =>
        Path.GetFullPath(yol).StartsWith(Kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Klasör adı bir Discord yapısı mı: "app-" ya da "phoenix-" ve 2–4 parçalı bir sürüm (app-1.0.9273, phoenix-2.0.101321).
    // Başka adlı klasörler (ör. app-ozel-ad) yapı sayılmaz: hedef seçilmez, paylaşılan özette adı yazılmaz.
    static readonly Regex surumKlasoru = new(@"^(app|phoenix)-(\d{1,9}(?:\.\d{1,9}){1,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static (Yapi Yapi, Version Surum)? KlasorYapisi(string ad) =>
        surumKlasoru.Match(ad) is { Success: true } m && Version.TryParse(m.Groups[2].Value, out var v)
            ? (m.Groups[1].Value.Equals("app", StringComparison.OrdinalIgnoreCase) ? Yapi.Klasik : Yapi.Phoenix, v) : null;

    // Dosya Discord klasörünün hemen altındaki sürüm klasöründeyse yapısı; değilse (ör. dıştaki başlatıcı) null.
    public static Yapi? Aile(string yol)
    {
        if (!IcindeMi(yol) || Path.GetDirectoryName(yol) is not string klasor || Path.GetDirectoryName(klasor) is not string ust
            || !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(ust)), Kok, StringComparison.OrdinalIgnoreCase)) return null;
        return KlasorYapisi(Path.GetFileName(klasor))?.Yapi;
    }

    // Bir yapının kurulu en yeni Discord.exe'si; yoksa null. Yalnızca sürüm biçimli klasörler.
    public static string? EnYeni(Yapi aile) => (Directory.Exists(Klasor) ? Directory.GetDirectories(Klasor) : [])
        .Select(d => (Yol: Path.Combine(d, ExeAdi), Y: KlasorYapisi(Path.GetFileName(d))))
        .Where(x => x.Y?.Yapi == aile && File.Exists(x.Yol))
        .OrderByDescending(x => x.Y!.Value.Surum)
        .Select(x => x.Yol)
        .FirstOrDefault();

    static string Gun(DateTime t) => (DateTime.Now.Date - t.Date).Days switch { <= 0 => Dil.Sec("bugün", "today"), 1 => Dil.Sec("dün", "yesterday"), var n => string.Format(Dil.Sec("{0} gün önce", "{0} days ago"), n) };

    public static string Kisalt(string yol) =>
        yol.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

    // Bu oturumdaki, bu kullanıcıya ait Discord.exe süreçleri. Kapanmış ama listeden düşmemiş olanlar alınmaz.
    public static List<Surecim> Listele()
    {
        var liste = new List<Surecim>();
        foreach (var s in Surec.Hepsi())
        {
            if (!s.Ad.Equals(ExeAdi, StringComparison.OrdinalIgnoreCase) || Surec.Oturum(s.Pid) != oturum) continue;
            using var h = Surec.Ac(s.Pid, Surec.SinirliSorgu, out bool yok);
            if (yok) continue;
            if (h == null) { liste.Add(new(s.Pid, s.Ust, null, null, null)); continue; } // hiçbir bilgi alınamadı
            if (!Surec.Calisiyor(h)) continue;
            var (kullanici, yonetici) = Surec.Kimlik(h);
            if (kullanici != null && ben != null && kullanici != ben) continue; // başka bir Windows hesabının
            liste.Add(new(s.Pid, s.Ust, Surec.Yol(h), kullanici != null && kullanici == ben ? Surec.Baslama(h) : null, yonetici));
        }
        return liste;
    }

    public static bool Acik => Listele().Count > 0;

    static Surec.Bellek? BellekOku(int pid, bool ortam)
    {
        using var h = Surec.Ac(pid, Surec.SinirliSorgu | Surec.BellekOku);
        return h == null ? null : Surec.Oku(h, ortam ? ProxyDegiskenleri : null);
    }

    // Asıl Discord süreçleri: app-/phoenix- içinde, üst süreci app-/phoenix- içindeki bir Discord olmayan (dıştaki başlatıcı sayılmaz),
    // komut satırında --type= olmayan. Önce üst sürece göre aday seçilir, yalnızca adayların belleği okunur. Komut satırı okunamazsa
    // aday asıl sayılır. Ortamdan yalnızca dört proxy değişkeni alınır.
    public static List<(Surecim S, Surec.Bellek? B)> AnaSurecler(List<Surecim>? liste = null)
        => AdaylariOku(liste ?? Listele(), null, BellekOku);

    // Sadece düzenli takip daha önce işlenen kimlikleri atlar. İlk denetim ve elle
    // tanılama tam listeyi görmeli. Üst süreç ilişkisini elemeden önce belirle.
    internal static List<(Surecim S, Surec.Bellek? B)> AdaylariOku(List<Surecim> liste,
        HashSet<(int, DateTime?)>? bilinen, Func<int, bool, Surec.Bellek?> oku)
    {
        var uygulamaPidleri = liste.Where(x => x.Aile != null).Select(x => x.Pid).ToHashSet();
        var sonuc = new List<(Surecim, Surec.Bellek?)>();
        foreach (var x in liste.Where(x => (x.Yol == null || x.Aile != null) && !uygulamaPidleri.Contains(x.Ust)))
        {
            if (x.Baslama != null && bilinen?.Contains((x.Pid, x.Baslama)) == true) continue;
            var b = Etkin && x.Bizim && x.Baslama != null ? oku(x.Pid, true) : null;
            if (b?.KomutSatiri is not string k || !k.Contains("--type=")) sonuc.Add((x, b));
        }
        return sonuc;
    }

    // Süreçlerin hepsi Discord klasöründen, açılış zamanları biliniyor ve hepsi yeni mi?
    public static bool YeniAcildi(IReadOnlyList<Surecim> s, DateTime simdi, DateTime sinir, bool bilgisayarAcilisi) =>
        s.Count > 0 && s.All(x => x.Bizim && x.Baslama is DateTime b
            && (bilgisayarAcilisi ? simdi - b < TimeSpan.FromMinutes(3) : b > sinir && simdi - b < YeniSinir));

    // Yeniden açılacak Discord, hiçbir şey kapatılmadan önce:
    // 1) Çalışan Discord varsa onun yapısının en yenisi. İki farklı yapı aynı anda çalışıyorsa belirsiz.
    // 2) Kapalıysa Discord başlatıcısının son seçimi (geçmişteki bir seçim; zamanıyla yazılır).
    // 3) Yalnızca bir yapı kuruluysa o. Değilse belirsiz.
    public static Hedef HedefSec(List<Surecim> liste)
    {
        var aileler = liste.Select(x => x.Aile).OfType<Yapi>().Distinct().ToList();
        if (aileler.Count > 1)
            return new(null, Dil.Sec("Klasik ve Phoenix Discord aynı anda çalışıyor, hangisinin açılacağı belli değil. Discord'a dokunulmadı.", "Both classic Discord and Phoenix are running. Cannot choose a client. Discord was left untouched."));
        if (aileler.Count == 1)
            return EnYeni(aileler[0]) is string e ? new(e, string.Format(Dil.Sec("çalışan Discord'un yapısı ({0})", "running Discord client ({0})"), YapiAdi(aileler[0])))
                : new(null, Dil.Sec("Çalışan Discord'un kurulu dosyası bulunamadı. Discord'a dokunulmadı.", "Could not find the installed executable for the running client. Discord was left untouched."));
        // Başlatıcının son seçimi: günlük yeterince yeniyse ve seçilen yapıdan kurulu bir sürüm varsa. Seçilen klasörün artık olmaması
        // olağan (Discord güncellenince eski sürüm klasörünü siliyor); aynı yapının en yenisi açılır.
        if (DiscordKaydi.BaslaticiSecimi(Path.Combine(Klasor, "updater_launcher.log")) is { } secim && DateTime.Now - secim.Zaman < BaslaticiTazeligi
            && KlasorYapisi(secim.Klasor)?.Yapi is Yapi a && EnYeni(a) is string s)
            return new(s, string.Format(Dil.Sec("Discord başlatıcısının son seçimi ({0}; başlatıcı günlüğü {1} değişti)", "last Discord launcher choice ({0}, launcher log changed {1})"), YapiAdi(a), Gun(secim.Zaman)));
        var kurulu = new[] { Yapi.Klasik, Yapi.Phoenix }.Where(x => EnYeni(x) != null).ToList();
        if (kurulu.Count == 1) return new(EnYeni(kurulu[0]), string.Format(Dil.Sec("kurulu tek yapı ({0})", "only installed client ({0})"), YapiAdi(kurulu[0])));
        return new(null, kurulu.Count == 0 ? Dil.Sec("Discord bu bilgisayarda bulunamadı.", "Discord was not found on this computer.")
            : Dil.Sec("Discord'un hangi yapısının (klasik ya da Phoenix) açılacağı belli değil. Discord'u kendi ikonundan aç, Altıgeçit Lite onu yakalar.", "Cannot choose between classic Discord and Phoenix. Open Discord from its own icon so Lite can detect it."));
    }

    public static string YapiAdi(Yapi a) => a == Yapi.Klasik ? Dil.Sec("klasik", "classic") : "Phoenix";

    // Discord şu anda kendini güncelliyor mu? Kurulumun ortasında kapatmak Discord'u bozabilir. Eski izler sayılmaz.
    // Her yapı (APP, PHOENIX) ayrı değerlendirilir: bir yapının yeni günlük oturumu öbürünün süren kurulumunu bitmiş saymaz.
    // Kurulumu çalışan Discord'un içindeki güncelleyici yapar: çalışan en eski Discord'un açılışından önceki izler kapanmış bir
    // Discord'dan kalmadır, sayılmaz. Discord çalışmıyorsa kapatılacak bir şey yoktur. Açılış zamanı okunamıyorsa bütün izler sayılır.
    public static string? GuncellemeSuruyor(List<Surecim>? liste = null)
    {
        liste = (liste ?? Listele()).Where(x => x.Bizim || x.Yol == null).ToList(); // başka klasördeki Discord bu klasörü güncellemez
        if (liste.Count == 0) return null;
        DateTime calisandan = liste.Min(x => x.Baslama ?? DateTime.MinValue);
        string hazirlik = Path.Combine(Klasor, "__discord_updater_host_install_staging");
        if (Directory.Exists(hazirlik) && Directory.GetLastWriteTime(hazirlik) is var hz && DateTime.Now - hz < GuncellemeTazeligi && hz >= calisandan)
            return Dil.Sec("güncelleme dosyaları hazırlanıyor", "preparing update files");
        if (DiscordKaydi.Oku() is { Count: > 0 } oturumlar
            && DiscordKaydi.SurenKurulum(oturumlar, DateTime.Now, GuncellemeTazeligi, calisandan) is string aile)
            return string.Format(Dil.Sec("{0} güncelleme kuruluyor", "installing the {0} update"), (aile == "APP" ? Dil.Sec("klasik", "classic") : "Phoenix"));
        return null;
    }

    // Saniyede bir çağrılır (otomatik yakalama açıksa). Discord kendi ikonundan yeni açıldıysa Altıgeçit Lite üzerinden yeniden başlatır.
    // Önceden açık olan (belki görüşmedeki) Discord'a dokunmamak için süreçlerin HEPSİ yeni ve doğrulanmış olmalı.
    // Bilgisayar açılırken Discord Altıgeçit Lite'tan önce başlamış olabilir: ilk bakışta son 3 dakikada açılanı da yakala.
    // Yeni açıldığı bir kez görülen Discord hatırlanır: bekleme süresi, başlatıcı ya da güncelleme yüzünden hemen ele alınamazsa sonraki
    // bakışlarda, artık "yeni" olmasa da yakalanır. O arada kullanıcı görüşmeye girmiş olabilir: Discord'un UDP soketi varsa (sesi UDP ile gider) dokunulmaz; soket kalıcıysa bildirilip bırakılır.
    public static void Izle(int port, bool bilgisayarAcilisi = false)
    {
        if (!Etkin || Mesgul || Kapaniyor || bizim is { HasExited: false }) return;
        var s = Listele();
        if (s.Count == 0) // başlatıcı kapanmış, asıl Discord henüz açılmamış olabilir: hatırlanan unutulmaz
        {
            udpSayisi = degisenSayisi = 0; // sayaçlar kapanan Discord'undu
            return;
        }
        if (s.Any(x => dokunulamayan.Contains((x.Pid, x.Baslama)))) return;
        bool yeni = YeniAcildi(s, DateTime.Now, bizim is { HasExited: true } ? bizim.ExitTime : acilis, bilgisayarAcilisi);
        if (!yeni && !Taninan(s)) { Unut(); return; }
        Hatirla(s, bilgisayarAcilisi);
        // Buradan sonraki her bekleme geçici: Discord hatırlandığı için sonraki bakışlarda, artık "yeni" olmasa da ele alınır.
        if (DateTime.Now - sonBaslatma < Bekleme) return;
        // İkona basınca önce dıştaki başlatıcı açılır, asıl Discord'u açıp kapanır. Yalnızca başlatıcı varken asıl Discord beklenir.
        if (s.All(x => x.Aile == null)) return;
        if (GuncellemeSuruyor(s) is string neden)
        {
            if (neden != sonErteleme) Bilgi?.Invoke(string.Format(Dil.Sec("Discord güncelleniyor ({0}); bitince Altıgeçit Lite üzerinden yeniden başlatılacak", "Discord is updating ({0}). Lite will restart it when the update finishes."), neden));
            sonErteleme = neden;
            return;
        }
        sonErteleme = null; // bitti: sonraki güncelleme yeniden yazılsın
        var analar = AnaSurecler(s);
        if (analar.Count == 0) return; // yalnızca kapanmakta olan bir Discord'un alt süreçleri
        if (analar.All(x => x.B?.Ortam is { } o && Degerlendir(o, port).Tamam)) { Unut(); return; } // ayarı zaten almış
        // UDP her otomatik yolda, son süreç kontrolünden sonra Kapat içinde sınanır.
        // Discord açılınca kendini hep ayarsız yeniden başlatıyorsa sonsuz döngüye girme.
        Otomatikler.RemoveAll(t => DateTime.Now - t > DonguSuresi);
        if (Otomatikler.Count >= 3)
        {
            Vazgec(s);
            Uyari?.Invoke(Dil.Sec("Discord kısa sürede üç kez yeniden başlatıldı ama her seferinde Altıgeçit Lite'ın ayarı olmadan açıldı; kendiliğinden bir daha ", "Discord restarted three times in quick succession without Lite’s settings. ") +
                Dil.Sec("denenmeyecek. \"Discord'u aç\" düğmesine bas. ", "Automatic retries have stopped. Select “Open Discord”. ") + YineOlursa, true);
            return;
        }
        _ = Arkada(YenidenBaslat(port, bilgisayarAcilisi || taninanAcilis, yalnizBunlar: s));
    }

    // Çalışan süreçlerin hepsi hatırlanan Discord'dan mı: kendisi, ondan (kapanmış olsa da) doğan ya da az önce açılmış bir süreç.
    static bool Taninan(List<Surecim> s)
    {
        if (taninan.Count == 0 || DateTime.Now - hatirlamaZamani > HatirlamaOmru || !s.All(x => x.Bizim && x.Baslama != null)) return false;
        var bilinen = new Dictionary<int, DateTime>(taninan);
        bool Bilinen(Surecim x) => bilinen.TryGetValue(x.Pid, out var t) && t == x.Baslama || bilinen.TryGetValue(x.Ust, out var u) && x.Baslama >= u;
        for (bool eklendi = true; eklendi;)
        {
            eklendi = false;
            foreach (var x in s.Where(Bilinen))
                if (!bilinen.TryGetValue(x.Pid, out var t) || t != x.Baslama) { bilinen[x.Pid] = x.Baslama!.Value; eklendi = true; }
        }
        return s.All(x => Bilinen(x) || DateTime.Now - x.Baslama < YeniSinir);
    }

    // Kapanmış süreçler de hatırda kalır: onlardan doğanlar tanınsın.
    static void Hatirla(List<Surecim> s, bool acilistan)
    {
        if (DateTime.Now - hatirlamaZamani > HatirlamaOmru) Unut();
        foreach (var x in s) if (x.Baslama is DateTime b) taninan[x.Pid] = b;
        taninanAcilis |= acilistan;
        hatirlamaZamani = DateTime.Now;
    }

    static void Vazgec(IEnumerable<Surecim> s)
    {
        foreach (var x in s) dokunulamayan.Add((x.Pid, x.Baslama));
        Unut();
    }

    // Otomatik yakalama kapatılınca da çağrılır: sonradan yeniden açılınca eski bir Discord'a dokunulmasın.
    public static void Unut()
    {
        taninan.Clear();
        taninanAcilis = false;
        sonErteleme = null;
        udpSayisi = degisenSayisi = 0;
    }

    // Discord açılırken alt süreçleri art arda doğar. Hiçbir şey kapatılmadıysa bu bir hata değil: sonraki bakışta yeniden denenir.
    sealed class SurecDegisti(string mesaj) : InvalidOperationException(mesaj);

    static async Task Arkada(Task gorev)
    {
        try { await gorev; }
        catch (SurecDegisti) when (++degisenSayisi != EnAzBakis) { } // üst üste sürerse bir kez yazılır
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException
                                    or System.ComponentModel.Win32Exception)
        {
            Uyari?.Invoke(string.Format(Dil.Sec("Discord yeniden başlatılamadı: {0}", "Could not restart Discord. {0}"), e.Message), true);
        }
    }

    // Açık Discord'ları kapatıp seçilen Discord'u Altıgeçit Lite'ın ayarıyla açar. Hedef seçilemezse ya da Discord güncelleniyorsa
    // hiçbir şey kapatılmaz. Kapatma ve bekleme arka planda: pencere donmaz.
    // Otomatik karar ile kullanıcının onay verdiği liste birbirinden ayrıdır.
    public static async Task YenidenBaslat(int port, bool bilgisayarAcilisi = false,
        IReadOnlyList<Surecim>? yalnizBunlar = null, IReadOnlyList<Surecim>? onaylanan = null)
    {
        if (!Etkin) throw new InvalidOperationException(Dil.Sec("Bu deneme kopyası (--sistemsiz) Discord'u kapatıp açmaz.", "This test instance (--sistemsiz) cannot restart Discord."));
        if (Mesgul) throw new InvalidOperationException(Dil.Sec("Discord şu anda yeniden başlatılıyor, birkaç saniye bekle.", "Discord is restarting. Wait a few seconds."));
        Mesgul = true;
        bool otomatik = yalnizBunlar != null;
        try
        {
            var karar = yalnizBunlar ?? onaylanan ?? Listele();
            var simdi = Listele();
            if (GuncellemeSuruyor(simdi) is string neden)
            {
                if (otomatik) return;
                throw new InvalidOperationException(string.Format(Dil.Sec("Discord şu anda güncelleniyor ({0}). Bitmesini bekle, sonra tekrar dene.", "Discord is updating ({0}). Wait for it to finish, then try again."), neden));
            }
            var hedef = HedefSec(simdi);
            if (hedef.Exe is not string exe)
            {
                if (yalnizBunlar != null) Vazgec(yalnizBunlar); // aynısı için her seferinde yeniden uyarma
                throw new InvalidOperationException(hedef.Aciklama);
            }
            Adim("basla");
            var (kalan, engel, kapatildi) = await Task.Run(() => Kapat(karar, otomatik, exe));
            // Kapatma başladıktan sonra çıkan engel (ör. araya giren kısa ömürlü bir süreç) kendiliğinden de kalkabilir.
            // Hiç Discord kalmadıysa yeniden aç, yoksa kullanıcının Discord'u kapalı kalırdı.
            if (kapatildi && (engel != null || kalan.Count > 0) && await Task.Run(HicKalmadi)) (kalan, engel) = ([], null);
            if (engel != Engel.Udp) udpSayisi = 0;
            if (engel != Engel.Degisti) degisenSayisi = 0;
            if (engel != null)
            {
                if (otomatik)
                {
                    if (kapatildi) Otomatikler.Add(sonBaslatma = DateTime.Now); // yarıda kalan deneme de bekleme süresine ve döngü sınırına sayılır
                    if (engel == Engel.Guncelleme && kapatildi)
                        throw new InvalidOperationException(Dil.Sec("Discord kapatılırken güncelleme başladı. Bitince Discord açılmazsa \"Discord'u aç\" düğmesine bas.", "An update started while Discord was closing. If Discord does not open when it finishes, select “Open Discord”."));
                    if (engel is Engel.Guncelleme or Engel.Iptal) return; // izlemeye devam et
                    if (engel == Engel.Udp && !kapatildi)
                    {
                        // Görüşmenin soketi açık kalır, açılıştakiler hemen kapanır. Soket varken hiçbir şey kapatılmaz; vazgeçmek için
                        // birkaç bakış boyunca sürmesi beklenir. Discord hatırlandığı için sonraki bakışta yeniden denetlenir.
                        if (udpSayisi++ == 0) udpIlk = DateTime.Now;
                        if (udpSayisi < EnAzBakis || DateTime.Now - udpIlk < UdpSuresi) return;
                    }
                    if (engel == Engel.Degisti && !kapatildi)
                        throw new SurecDegisti(Dil.Sec("Süreçler değişti veya yeni bir Discord açıldı. Yakalama yeniden değerlendirilecek.", "The processes changed or a new Discord instance started. Lite will check again."));
                    if (engel == Engel.Degisti) // bir kısmı kapatıldıktan sonra: sessiz geçme
                        throw new InvalidOperationException(KapatilamadiMesaji(kalan, true));
                    Vazgec(kalan);
                    foreach (var x in kalan) degerlendirilen.Add((x.Pid, x.Baslama));
                }
                throw new InvalidOperationException(engel switch
                {
                    Engel.Udp => Dil.Sec("Sesli görüşme olasılığı dışlanamadı. Discord'a dokunulmadı. Görüşme bittiyse \"Discord'u aç\" düğmesine bas.", "A voice call may be active. Discord was left untouched. If the call is over, select “Open Discord”."),
                    Engel.Degisti => Dil.Sec("Discord süreçleri değişti. Durumu kontrol edip yeniden onayla.", "Discord processes changed. Check the current state and confirm again."),
                    Engel.Guncelleme => Dil.Sec("Discord güncelleniyor. Bittiğinde tekrar dene.", "Discord is updating. Try again when it finishes."),
                    _ => KapatilamadiMesaji(kalan, false)
                });
            }
            if (kalan.Count > 0)
            {
                Vazgec(kalan); // aynıları için tekrar tekrar deneme
                throw new InvalidOperationException(KapatilamadiMesaji(kalan, false));
            }
            Adim("ac");
            sonBaslatma = DateTime.Now;
            if (otomatik) Otomatikler.Add(sonBaslatma);
            Ac(exe, port, bilgisayarAcilisi);
            Unut();
        }
        finally
        {
            Mesgul = false;
        }
    }

    static bool HicKalmadi()
    {
        for (int i = 0; i < 20; i++, Thread.Sleep(100)) if (Listele().Count == 0) return true;
        return false;
    }

    // Kapatıp açmanın adımları. Testler her adımda bir aksilik çıkarır (süreç ölür, yenisi doğar, Lite kapanır…).
    internal static Action<string> Adim = _ => { };

    enum Engel { Iptal, Degisti, Guncelleme, Udp, Yetki }

    // Önce grubun tamamını doğrula ve gerekli izinlerle tutamakları açık tut.
    // Bir süreçte bile yetki eksikse diğerlerini kapatarak yarım bir işlem başlatma.
    // Kapatildi: engelden önce en az bir süreç kapatılmış olabilir. Ondan sonra iş yarıda bırakılmaz: yakalama kapatılsa da kalanlar
    // kapatılıp Discord yeniden açılır, yoksa kullanıcının Discord'u kapalı kalırdı.
    static (List<Surecim> Kalan, Engel? Neden, bool Kapatildi) Kapat(IReadOnlyList<Surecim> karar, bool otomatik, string exe)
    {
        var bitis = DateTime.UtcNow + KapatmaSuresi;
        var izin = karar.ToDictionary(x => x.Pid);
        bool kapatildi = false;
        for (int tur = 0; tur < 5 && DateTime.UtcNow < bitis; tur++)
        {
            var grup = Listele();
            Adim($"liste{tur}");
            if (kapatildi && grup.Count == 0) break;
            if (otomatik && !kapatildi && (!OtomatikIzleme || Kapaniyor)) return (grup, Engel.Iptal, kapatildi);
            if (grup.Any(x => !x.Bizim || x.Baslama == null || x.Yonetici != false)) return (grup, Engel.Yetki, kapatildi);
            if (!otomatik && tur == 0 && grup.Count != karar.Count) return (grup, Engel.Degisti, kapatildi);
            // Yalnız doğrulanabilen üst süreç zincirini genişlet. Zaman sırası tek başına yeterli değildir.
            if (otomatik || tur > 0)
            {
                int eski;
                do
                {
                    eski = izin.Count;
                    foreach (var x in grup)
                        if (izin.TryGetValue(x.Ust, out var ust) && ust.Bizim && x.Baslama >= ust.Baslama
                            && x.Aile != null && Aile(exe) == x.Aile) izin.TryAdd(x.Pid, x);
                } while (izin.Count > eski);
            }
            if (grup.Any(x => !izin.TryGetValue(x.Pid, out var y) || x.Baslama != y.Baslama
                || !string.Equals(x.Yol, y.Yol, StringComparison.OrdinalIgnoreCase))) return (grup, Engel.Degisti, kapatildi);
            if (grup.Count == 0)
            {
                if (otomatik) return (grup, Engel.Iptal, kapatildi); // kullanıcı Discord'dan kendisi çıktı: geri açma
                break;
            }
            var tutamaklar = new List<SafeProcessHandle>();
            bool eksildi = false;
            try
            {
                foreach (var x in grup)
                {
                    var h = Surec.Ac(x.Pid, Surec.Sonlandir | Surec.Senkron | Surec.SinirliSorgu, out eksildi);
                    if (eksildi) break;
                    if (h == null) return (grup, Engel.Yetki, kapatildi);
                    tutamaklar.Add(h);
                    if (Surec.Baslama(h) != x.Baslama || !string.Equals(Surec.Yol(h), x.Yol, StringComparison.OrdinalIgnoreCase)
                        || ben == null || Surec.Kimlik(h) != (ben, false)) return (grup, Engel.Degisti, kapatildi);
                }
                Adim($"tutamak{tur}");
                if (eksildi) continue; // bir süreç bu arada kendiliğinden kapandı: listeyi yeniden al
                if (!File.Exists(exe) || grup.Any(x => x.Aile != null && x.Aile != Aile(exe))) return (grup, Engel.Degisti, kapatildi);
                if (GuncellemeSuruyor(grup) != null) return (grup, Engel.Guncelleme, kapatildi);
                if (otomatik && !kapatildi && UdpDenetimi(grup.Select(x => x.Pid).ToHashSet()) != false) return (grup, Engel.Udp, kapatildi);
                if (!grup.ToHashSet().SetEquals(Listele())) return (grup, Engel.Degisti, kapatildi);
                if (otomatik && !kapatildi && (!OtomatikIzleme || Kapaniyor)) return (grup, Engel.Iptal, kapatildi);
                // Hepsi kapanmadıysa sonraki tura geçilmez. Yani sonraki turda yalnızca bunlardan az önce doğmuş süreçler görülür:
                // görüşmede olamazlar, açılıştaki kısa UDP soketleri de işi yarıda bıraktırmamalı.
                Adim($"son{tur}");
                foreach (var h in tutamaklar) kapatildi |= Surec.Bitir(h);
                Adim($"bitti{tur}");
                if (!tutamaklar.All(h => Surec.Bekle(h, (int)(bitis - DateTime.UtcNow).TotalMilliseconds))) break;
                Adim($"beklendi{tur}");
            }
            finally { foreach (var h in tutamaklar) h.Dispose(); }
        }
        Adim("sonuc");
        var son = Listele();
        return (son, otomatik && !kapatildi && son.Count == 0 ? Engel.Iptal : null, kapatildi); // Lite kapatmadıysa kullanıcı çıkmıştır: geri açma
    }

    // Kesin olmayan teşhis kesinmiş gibi söylenmez: "yönetici" yalnızca Windows öyle dediyse.
    static string KapatilamadiMesaji(List<Surecim> kalan, bool otomatik)
    {
        if (kalan.Any(x => x.Yonetici == true)) return YoneticiUyarisi;
        if (kalan.FirstOrDefault(x => x.Yol != null && !x.Bizim) is { } baska)
            return string.Format(Dil.Sec("Başka bir klasörden açılmış bir Discord var ({0}). Altıgeçit Lite yalnızca {1} içindeki Discord'u ", "Discord is running from a different folder ({0}). Lite only closes Discord instances in {1}. "), baska.Yer, Kisalt(Klasor)) +
                   Dil.Sec("kapatıyor. O Discord'dan çık, sonra \"Discord'u aç\" düğmesine bas.", "Quit that instance, then select “Open Discord”.");
        if (otomatik && kalan.All(x => x.Bizim && x.Yonetici != true))
            return Dil.Sec("Discord kapatılırken yeni bir Discord açıldı; birazdan yeniden denenecek. Beklemek istemezsen \"Discord'u aç\" düğmesine bas.", "A new Discord instance started during shutdown. Lite will retry shortly. To start now, select “Open Discord”.");
        return Dil.Sec("Discord kapatılamadı, Windows izin vermedi (Discord yönetici olarak açılmış olabilir). Discord'dan tamamen çık ", "Windows prevented Lite from closing Discord. It may be running as administrator. Quit Discord completely ") +
               Dil.Sec("(saatin yanındaki Discord simgesine sağ tık > Discord'dan çık), sonra \"Discord'u aç\" düğmesine bas.", "(right-click its tray icon and choose Quit Discord), then select “Open Discord”.");
    }

    static void Ac(string exe, int port, bool bilgisayarAcilisi)
    {
        // Açılış seçenekleri klasik Discord'unkiler; Phoenix'in seçenekleri bilinmiyor, ona verilmez.
        string[] secenekler = bilgisayarAcilisi && Aile(exe) == Yapi.Klasik ? AcilisSecenekleri() : [];
        var b = new ProcessStartInfo(exe, secenekler) { WorkingDirectory = Path.GetDirectoryName(exe)! };
        if (!Kapaniyor) OrtamHazirla(b.Environment, port); // kapanacak proxy'nin adresi verilirse Discord'un güncelleyicisi ona takılır
        Process yeni;
        try { yeni = Process.Start(b)!; }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 740) // yalnızca yönetici olarak açılabiliyor
        {
            throw new InvalidOperationException(Dil.Sec("Discord'da \"Bu programı yönetici olarak çalıştır\" ayarı açık, Altıgeçit Lite onu bu yüzden açamıyor. ", "Lite cannot open Discord while “Run this program as an administrator” is enabled. ") +
                Dil.Sec("Discord.exe'ye ya da kısayoluna sağ tık > Özellikler > Uyumluluk sekmesinden işareti kaldır.", "Right-click Discord.exe or its shortcut, open Properties and clear the checkbox on the Compatibility tab."));
        }
        bizim?.Dispose();
        bizim = yeni;
        kontrolZamani = DateTime.Now + KontrolSuresi;
        if (!Kapaniyor) Bilgi?.Invoke(string.Format(Dil.Sec("Discord Altıgeçit Lite üzerinden açıldı ({0}, PID {1})", "Lite opened Discord ({0}, PID {1})"), Path.GetFileName(Path.GetDirectoryName(exe)), yeni.Id));
    }

    // Yalnızca açılan Discord'un ortamı değişir; Windows'unki değil.
    public static void OrtamHazirla(IDictionary<string, string?> o, int port)
    {
        o["HTTPS_PROXY"] = o["ALL_PROXY"] = $"http://127.0.0.1:{port}";
        o.Remove("REQUEST_METHOD"); // tanımlıysa güncelleyici bütün proxy ayarlarını yok sayar
        string? no = o.TryGetValue("NO_PROXY", out var a) ? a : o.TryGetValue("no_proxy", out var k) ? k : null;
        o.Remove("NO_PROXY");
        o.Remove("no_proxy");
        o["NO_PROXY"] = NoProxySuz(no, Siteler); // boş kalırsa güncelleyici Windows'un istisna listesini okur
    }

    // NO_PROXY'den Discord'u (gömülü listedeki siteleri) kapsayabilecek girdileri çıkarır, gerisini korur. Bilerek geniş: Discord'un
    // güncelleyicisi dışındaki Rust modülleri de (discord_cloudsync, discord_dispatch) aynı kütüphaneyle başka adreslere bağlanıyor.
    public static string NoProxySuz(string? deger, string[] siteler)
    {
        var kalan = (deger ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(g => !Kapsar(g, siteler)).ToList();
        return kalan.Count > 0 ? string.Join(",", kalan) : "localhost,127.0.0.1";
    }

    // Bir NO_PROXY girdisi listedeki bir siteyi (ya da alt adını) kapsıyor mu? IP ve IP aralıkları kapsamaz.
    public static bool Kapsar(string girdi, string[] siteler)
    {
        if (girdi == "*") return true;
        if (!girdi.Any(char.IsAsciiLetter) || girdi.Contains(':') || girdi.Contains('/')) return false;
        string d = girdi.ToLowerInvariant().TrimStart('*').TrimStart('.');
        return d.Length == 0 || siteler.Any(s => s == "*" || s == d || s.EndsWith("." + d, StringComparison.Ordinal)
                                                || d.EndsWith("." + s, StringComparison.Ordinal));
    }

    // hyper-util 0.1.21'in NO_PROXY kuralının aynısı (DomainMatcher, IpMatcher): bu liste bu hedefi proxy'siz mi gönderir?
    // windowsIstisnasi: liste Windows'un ProxyOverride'ından geliyorsa ';' ',' olur ve "*." temizlenir (normalize_proxy_override).
    public static bool NoProxyKapsar(string? liste, string hedef, bool windowsIstisnasi = false)
    {
        if (string.IsNullOrWhiteSpace(liste)) return false;
        if (windowsIstisnasi) liste = string.Join(",", liste.Split(';').Select(x => x.Trim())).Replace("*.", "");
        bool hedefIp = IPAddress.TryParse(hedef.Trim('[', ']'), out var ip);
        foreach (string g in liste.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            if (g == "*") return true;
            if (IPNetwork.TryParse(g, out var ag)) { if (hedefIp && ag.Contains(ip!)) return true; continue; }
            if (IPAddress.TryParse(g, out var adres)) { if (hedefIp && adres.Equals(ip)) return true; continue; }
            if (hedefIp) continue;
            if (string.Equals(g, hedef, StringComparison.OrdinalIgnoreCase)
                || g.StartsWith('.') && string.Equals(g[1..], hedef, StringComparison.OrdinalIgnoreCase)) return true;
            if (hedef.Length > g.Length && hedef.EndsWith(g, StringComparison.OrdinalIgnoreCase)
                && (g.StartsWith('.') || hedef[hedef.Length - g.Length - 1] == '.')) return true;
        }
        return false;
    }

    static bool BizimAdres(string? deger, int port) =>
        !string.IsNullOrWhiteSpace(deger)
        && Uri.TryCreate(deger.Contains("://") ? deger : "http://" + deger, UriKind.Absolute, out var u)
        && u.Host is "127.0.0.1" or "localhost" && u.Port == port;

    // hyper-util bir değeri proxy adresi olarak ayrıştırabilir mi (kabaca: "http=...;https=..." biçimini ayrıştıramaz)
    static bool Ayrisir(string? d) => !string.IsNullOrWhiteSpace(d) && !d.Contains('=') && !d.Contains(';');

    static (bool, string?, string?) WindowsElleProxy()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            return (k?.GetValue("ProxyEnable") is int i && i != 0, k?.GetValue("ProxyServer") as string, k?.GetValue("ProxyOverride") as string);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return (false, null, null); }
    }

    // Kişisel bilgi vermeden elle girilen proxy'nin yeri
    public static string ProxyYeri(string sunucu, int port) =>
        BizimAdres(sunucu, port) ? "Altıgeçit Lite" :
        Uri.TryCreate(sunucu.Contains("://") ? sunucu : "http://" + sunucu, UriKind.Absolute, out var u) && u.IsLoopback
            ? string.Format(Dil.Sec("bu bilgisayarda, port {0}", "this computer, port {0}"), u.Port) : Dil.Sec("başka bir adres", "another address");

    // Bu ortamla çalışan güncelleyicinin PROXY AYARI Altıgeçit Lite'a yönlendiriyor mu? (hyper-util 0.1.21 Matcher::from_system sırası)
    // Bu yalnızca ayardır: bağlantının gerçekten geçtiği Tanılama'da "gözlenen bağlantı" satırından, güncellemenin sonucu da
    // Discord'un kendi kaydından anlaşılır. Sorun varsa ne yapılacağı da döner.
    public enum ProxyDurumu { Uygun, IstekOrtami, Ayarsiz, WindowsElle, DigerProxy, Istisna }

    public readonly record struct Degerlendirme(ProxyDurumu Durum, string Aciklama, string? Uyari)
    {
        public bool Tamam => Durum == ProxyDurumu.Uygun;
        public bool DevirUyarisi(bool devir) => devir && Durum == ProxyDurumu.Ayarsiz;
        public bool Bildirim => Durum is ProxyDurumu.IstekOrtami or ProxyDurumu.WindowsElle or ProxyDurumu.Istisna;
    }

    public static Degerlendirme Degerlendir(IReadOnlyDictionary<string, string> o, int port, string hedef = GuncellemeAdresi)
    {
        if (o.ContainsKey("REQUEST_METHOD"))
            return new(ProxyDurumu.IstekOrtami, Dil.Sec("REQUEST_METHOD tanımlı, proxy ayarları yok sayılıyor", "REQUEST_METHOD is set, proxy settings ignored"),
                Dil.Sec("Discord'un ortamında REQUEST_METHOD değişkeni var; güncelleyicisi bu yüzden proxy kullanmıyor. \"Discord'u aç\" düğmesine bas, ", "REQUEST_METHOD is set in Discord’s environment, so the updater ignores proxies. Select “Open Discord”. ") +
                Dil.Sec("Altıgeçit Lite bu değişkeni kendi açtığı Discord'a vermiyor.", "Lite omits this variable when it starts Discord."));
        var (elleAcik, elleSunucu, istisnalar) = ElleProxy();
        string? https = o.GetValueOrDefault("HTTPS_PROXY");
        bool elle = false;
        if (string.IsNullOrEmpty(https) && elleAcik && !string.IsNullOrEmpty(elleSunucu)) { https = elleSunucu; elle = true; }
        string? etkin = Ayrisir(https) ? https : Ayrisir(o.GetValueOrDefault("ALL_PROXY")) ? o["ALL_PROXY"] : null;
        if (etkin == null)
            return new(ProxyDurumu.Ayarsiz, Dil.Sec("proxy ayarı yok, doğrudan bağlanır", "no proxy configured, connects directly"), AyarsizUyarisi);
        if (!BizimAdres(etkin, port))
            return elle
                ? new(ProxyDurumu.WindowsElle, string.Format(Dil.Sec("Windows'un elle girilen proxy'sine yönlendiriyor ({0})", "uses the manual Windows proxy ({0})"), ProxyYeri(etkin, port)),
                   Dil.Sec("Windows'ta elle girilmiş bir proxy açık ve Discord'un güncelleyicisi Altıgeçit Lite yerine onu kullanıyor. ", "Discord’s updater uses the manual Windows proxy instead of Lite. ") +
                   Dil.Sec("Ayarlar > Ağ ve internet > Ara sunucu (Proxy) bölümünde elle ara sunucu kurulumunu kapat ya da o proxy'yi kaldır, ", "Turn off the manual proxy in Settings > Network & internet > Proxy or remove that proxy. ") +
                   Dil.Sec("sonra \"Discord'u aç\" düğmesine bas.", "Then select “Open Discord”."))
                : new(ProxyDurumu.DigerProxy, Dil.Sec("başka bir proxy'ye yönlendiriyor", "uses a different proxy"), Dil.Sec("Discord'un güncelleyicisi Altıgeçit Lite'a değil, başka bir proxy'ye yönlendiriliyor ", "Discord’s updater uses another proxy instead of Lite. ") +
                   Dil.Sec("(başka bir Altıgeçit Lite ya da proxy programı olabilir). Güncelleme ekranında takılırsa \"Discord'u aç\" düğmesine bas.", "It could be another instance of Lite or a different proxy app. If the update stalls, select “Open Discord”."));
        string? no = o.GetValueOrDefault("NO_PROXY");
        bool windows = string.IsNullOrEmpty(no) && elleAcik;
        if (windows) no = istisnalar;
        if (NoProxyKapsar(no, hedef, windows))
            return new(ProxyDurumu.Istisna, string.Format(Dil.Sec("{0} {1} adresini proxy'siz gönderiyor", "{0} bypasses the proxy for {1}"), (windows ? Dil.Sec("Windows'un proxy istisnaları", "Windows proxy exceptions") : "NO_PROXY"), hedef),
                Dil.Sec("Discord'un güncelleyicisi proxy istisnaları yüzünden Altıgeçit Lite'ı atlıyor. \"Discord'u aç\" düğmesine bas, ", "Proxy exceptions make Discord’s updater bypass Lite. Select “Open Discord”. ") +
                Dil.Sec("Altıgeçit Lite kendi açtığı Discord'da bunu düzeltiyor.", "Lite corrects this for the instance it starts."));
        return new(ProxyDurumu.Uygun, Dil.Sec("Altıgeçit Lite'a yönlendiriyor", "routed through Altıgeçit Lite"), null);
    }

    // Saniyede bir çağrılır. Otomatik yakalama açıksa 5 saniyede bir, her durumda Altıgeçit Lite Discord'u açtıktan 8 sn sonra:
    // çalışan asıl Discord'un ortamını okuyup güncelleyicisinin proxy ayarının Altıgeçit Lite'a yönlendirip yönlendirmediğine bakar.
    // Her Discord için en fazla bir kez uyarır.
    public static string KapanmaSuresi(double saniye) => saniye < 1 ? Dil.Sec("hemen", "immediately") : string.Format(Dil.Sec("{0:0} sn içinde", "within {0:0} s"), saniye);

    public static void Takip(int port, bool otomatik = true)
    {
        if (!Etkin || Mesgul) return;
        bool ilkKontrol = kontrolZamani is DateTime k && DateTime.Now >= k;
        if (!otomatik && !ilkKontrol) return;
        if (!ilkKontrol && DateTime.Now - sonDenetim < TimeSpan.FromSeconds(5)) return;
        sonDenetim = DateTime.Now;
        var liste = Listele();
        // Yalnızca uyarı geçmişini temizle. Aynı PID'nin açılış zamanı o an
        // okunamıyorsa kaydı koru. Yakalama engelleri ayrı bir kümede tutulur.
        degerlendirilen.RemoveWhere(k => !liste.Any(x => x.Pid == k.Item1 && (x.Baslama == null || x.Baslama == k.Item2)));
        var analar = AdaylariOku(liste, ilkKontrol ? null : degerlendirilen, BellekOku);
        // Altıgeçit Lite'ın açtığı Discord'dan sonraki kontrol süresi içinde açılan: ondan devralmış olabilir.
        bool Devralan(Surecim s) => ilkKontrol && bizim != null && s.Baslama is DateTime t
            && t >= bizim.StartTime.AddSeconds(-1) && t <= bizim.StartTime + KontrolSuresi;
        if (ilkKontrol)
        {
            kontrolZamani = null;
            if (bizim is { HasExited: true } && !analar.Any(a => Devralan(a.S)) && bizim.ExitTime - bizim.StartTime <= KontrolSuresi)
            {
                double sn = (bizim.ExitTime - bizim.StartTime).TotalSeconds;
                Uyari?.Invoke(string.Format(Dil.Sec("Altıgeçit Lite'ın açtığı Discord {0} kapandı ve yeniden açılmadı. ", "The Discord instance started by Lite closed {0} and did not reopen. "), KapanmaSuresi(sn)) +
                    Dil.Sec("Discord'u tekrar aç. ", "Open Discord again. ") + YineOlursa, true);
            }
        }
        foreach (var (s, b) in analar)
        {
            bool yeni = s.Baslama is DateTime t && DateTime.Now - t < YeniSinir + TimeSpan.FromSeconds(5);
            bool devralan = Devralan(s);
            // Yeni açılanı otomatik yakalama ele alır; Altıgeçit Lite'ın açtığına ve ondan devralana ilk kontrol zamanında bakılır.
            if (!devralan && (yeni || DateTime.Now - sonBaslatma < Bekleme)) continue;
            if (taninan.TryGetValue(s.Pid, out var ht) && ht == s.Baslama && DateTime.Now - hatirlamaZamani < TimeSpan.FromSeconds(5)) continue; // Izle ele alacak
            if (!degerlendirilen.Add((s.Pid, s.Baslama))) continue;
            bool bizimki = bizim != null && !bizim.HasExited && bizim.Id == s.Pid;
            if (b?.Ortam is not { } o)
            {
                if (s.Yonetici == true) Uyari?.Invoke(YoneticiUyarisi, true);
                continue; // okunamadı: Tanılama'da "bilinmiyor"
            }
            var deger = Degerlendir(o, port);
            if (deger.Tamam)
            {
                if (!bizimki && bizim != null) Bilgi?.Invoke(string.Format(Dil.Sec("Discord kendini yeniden başlattı (PID {0}), Altıgeçit Lite'ın ayarı korunuyor", "Discord restarted itself (PID {0}) and kept Lite’s settings"), s.Pid));
                continue;
            }
            if (bizimki && !BizimAdres(o.GetValueOrDefault("ALL_PROXY"), port) && !BizimAdres(o.GetValueOrDefault("HTTPS_PROXY"), port))
                // Discord davranışını değiştirmiş demektir.
                Uyari?.Invoke(Dil.Sec("Discord, Altıgeçit Lite'ın verdiği proxy ayarını silmiş; güncelleyicisi Altıgeçit Lite'ı kullanmayabilir. ", "Discord removed the proxy settings supplied by Lite. Its updater might not use Lite. ") +
                    TaniYardimi, true);
            else if (deger.DevirUyarisi(devralan && bizim is { HasExited: true }))
                Uyari?.Invoke(Dil.Sec("Altıgeçit Lite'ın açtığı Discord hemen kapandı, yerine Altıgeçit Lite'ın ayarını almamış bir Discord çalışıyor. ", "The Discord instance started by Lite closed immediately. Its replacement did not inherit Lite’s settings. ") +
                    Dil.Sec("Discord'dan tamamen çık (saatin yanındaki Discord simgesine sağ tık > Discord'dan çık), sonra \"Discord'u aç\" düğmesine bas.", "Quit Discord completely (right-click its tray icon and choose Quit Discord), then select “Open Discord”."), true);
            else // ayarsız ya da başka proxy'li Discord sık görülür ve çoğu zaman sorun çıkarmaz: bildirimsiz
                Uyari?.Invoke(deger.Uyari!, deger.Bildirim);
        }
    }

    // Discord Windows'la açılırken öne geçmez, ayarlıysa küçük başlar. Yeniden başlatınca da öyle kalsın.
    static string[] AcilisSecenekleri()
    {
        try
        {
            using var ayar = JsonDocument.Parse(File.ReadAllText(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "settings.json")));
            if (ayar.RootElement.TryGetProperty("START_MINIMIZED", out var kucuk) && kucuk.ValueKind == JsonValueKind.True)
                return ["--start-inactive", "--start-minimized"];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
        return ["--start-inactive"];
    }

    // Tanılama sekmesi için. Değişkenlerin değerleri değil, yalnızca ne oldukları yazılır.
    // paylasim: panoya kopyalanan özet. Klasör yolu ve PID yok; klasör adı yalnızca sürüm biçimindeyse (app-1.0.9273), hata türü
    // yalnızca tanımlı türlerdense yazılır.
    // Yalnızca yardım açıldığında. Eski ya da belirsiz oturumlar için hata atfetme.
    public static string BaglantiIpucu(int port, bool otomatik)
    {
        if (!Etkin) return Dil.Sec("Deneme modunda Discord kontrol edilmez.", "Lite does not check Discord in test mode.");
        string belirsiz = Dil.Sec("Discord durumu doğrulanamadı. Tanılama'da güncelleme sonucuna ve proxy ayarına bak.", "Could not verify Discord’s status. Check the update result and proxy settings in Diagnostics.");
        try
        {
            var liste = Listele();
            if (GuncellemeSuruyor(liste) != null)
                return Dil.Sec("Discord güncelleme yüklüyor. Yeniden başlatmadan önce tamamlanmasını bekle.", "Discord is installing an update. Wait until it finishes before restarting.");
            if (liste.Count == 0)
            {
                if (!Directory.Exists(Klasor)) return Dil.Sec("Discord bulunamadı. Yalnız tarayıcı kullanıyorsan Discord kurmana gerek yok.", "Discord was not found. You can use your browser without installing Discord.");
                return otomatik ? Dil.Sec("Discord kapalı. Kendi simgesinden açabilirsin. Güncellemede takılırsa Lite'taki “Discord'u aç” düğmesini kullan.", "Discord is closed. Open it from its own icon. If the update stalls, select “Open Discord” in Lite.")
                    : Dil.Sec("Otomatik yakalama kapalı. Discord'u Lite'taki “Discord'u aç” düğmesinden başlat.", "Automatic detection is off. Start Discord using “Open Discord” in Lite.");
            }
            if (liste.Any(s => s.Yonetici == true)) return YoneticiUyarisi;
            var ana = AnaSurecler(liste);
            if (ana.Count != 1) return belirsiz;
            var (s, b) = ana[0];
            if (s.Baslama is not DateTime bas || s.Aile == null) return belirsiz;
            if (b?.Ortam is { } ortam && Degerlendir(ortam, port) is { Tamam:false } deger)
                return Dil.Sec("Discord güncelleyicisi Lite'ı kullanmıyor (", "Discord’s updater is not using Lite (") + deger.Aciklama +
                    Dil.Sec("). Görüşmen bittikten sonra “Discord'u aç” ile yeniden dene.", "). When your call ends, try “Open Discord” again.");
            var oturumlar = DiscordKaydi.Oku();
            if (oturumlar == null) return belirsiz;
            var (ot, karisik) = DiscordKaydi.Eslestir(oturumlar, bas, []);
            if (karisik || ot == null) return belirsiz;
            var sonuc = DiscordKaydi.Durum(ot, s.Aile == Yapi.Phoenix ? "PHOENIX" : "APP");
            return sonuc?.Basarili switch
            {
                false => Dil.Sec("Discord son güncelleme denemesinde hata bildirdi. Tanılama'da “Gözlenen bağlantı” ve “Güncelleme sonucu” satırlarını kontrol et. Görüşmen bitince “Discord'u aç” ile yeniden deneyebilirsin.", "Discord reported an update error. Check “Observed connection” and “Update result” in Diagnostics. When your call ends, try “Open Discord” again."),
                true => Dil.Sec("Discord'un bu oturumdaki güncelleme denetimi başarılı. Sorun sürüyorsa Hatalar sekmesindeki son bağlantıları kontrol et.", "Discord checked for updates successfully in this session. If the issue persists, check recent connections under Errors."),
                _ => belirsiz
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException) { return belirsiz; }
    }

    public static List<(string Ad, string Deger)> TaniSatirlari(int port, bool yakalama, bool paylasim)
    {
        var r = new List<(string, string)>();
        string KlasorAdi(string? ad) => ad == null ? "?" : !paylasim || KlasorYapisi(ad) != null ? ad : Dil.Sec("tanınmayan klasör", "unrecognized folder");
        string[] klasorler = Directory.Exists(Klasor)
            ? Directory.GetDirectories(Klasor).Select(d => Path.GetFileName(d)).Where(a => Regex.IsMatch(a, "^(app|phoenix)-", RegexOptions.IgnoreCase)).Order().ToArray()
            : [];
        var yapilar = klasorler.Where(a => !paylasim || KlasorYapisi(a) != null).ToList();
        int taninmayan = klasorler.Length - yapilar.Count;
        r.Add((Dil.Sec("Kurulu", "Installed"), klasorler.Length == 0 ? Dil.Sec("bulunamadı", "not found")
            : string.Join(", ", yapilar) + (taninmayan > 0 ? string.Format(Dil.Sec("{0}{1} tanınmayan klasör", "{0}unrecognized folders ({1})"), (yapilar.Count > 0 ? ", " : ""), taninmayan) : "")));
        var liste = Listele();
        var hedef = HedefSec(liste);
        r.Add((Dil.Sec("Açılacak Discord", "Discord launch target"), hedef.Exe == null ? Dil.Sec("BELİRSİZ: ", "UNKNOWN: ") + hedef.Aciklama
            : $"{KlasorAdi(Path.GetFileName(Path.GetDirectoryName(hedef.Exe)))} ({hedef.Aciklama})"));
        if (DiscordKaydi.BaslaticiSecimi(Path.Combine(Klasor, "updater_launcher.log")) is { } secim)
            r.Add((Dil.Sec("Başlatıcının son seçimi", "Last launcher choice"), string.Format(Dil.Sec("{0}; başlatıcı günlüğü {1} değişti ({2:dd.MM HH:mm})", "{0}, launcher log changed {1} ({2:dd.MM HH:mm})"), KlasorAdi(secim.Klasor), Gun(secim.Zaman), secim.Zaman)
                + (DateTime.Now - secim.Zaman >= BaslaticiTazeligi ? string.Format(Dil.Sec(", {0} günden eski: kullanılmıyor", ", over {0} days old, ignored"), BaslaticiTazeligi.Days) : "")));
        if (GuncellemeSuruyor() is string g) r.Add((Dil.Sec("Güncelleme", "Update"), Dil.Sec("SÜRÜYOR: ", "IN PROGRESS: ") + g));
        r.Add((Dil.Sec("Otomatik yakalama", "Auto-detect Discord"), !Etkin ? Dil.Sec("kapalı (deneme kopyası)", "off (test instance)") : yakalama ? Dil.Sec("açık", "on") : Dil.Sec("kapalı", "off")));
        r.Add((Dil.Sec("Çalışan Discord süreci", "Discord processes"), liste.Count == 0 ? Dil.Sec("yok", "none") : $"{liste.Count}"));
        foreach (var x in liste.Where(x => !x.Bizim))
            r.Add((Dil.Sec("  Discord klasörü dışında", "  Outside Discord folder"), paylasim ? Dil.Sec("1 süreç", "1 process") : $"PID {x.Pid}, {x.Yer}"));
        var oturumlar = DiscordKaydi.Oku();
        var analar = AnaSurecler(liste);
        foreach (var (s, b) in analar)
        {
            string yapi = KlasorAdi(s.Yol == null ? null : Path.GetFileName(Path.GetDirectoryName(s.Yol)));
            r.Add((Dil.Sec("Asıl Discord", "Main Discord process"), (paylasim ? "" : $"PID {s.Pid}, ") + string.Format(Dil.Sec("{0}, açılış ", "{0}, started "), yapi) + (s.Baslama is DateTime t ? $"{t:HH:mm:ss}" : Dil.Sec("bilinmiyor", "unknown"))));
            r.Add((Dil.Sec("  Yetki", "  Privileges"), s.Yonetici switch { true => Dil.Sec("YÖNETİCİ", "ADMINISTRATOR"), false => "normal", null => Dil.Sec("bilinmiyor", "unknown") }));
            r.Add((Dil.Sec("  Altıgeçit Lite mi açtı", "  Started by Lite"), BizimMi(s.Pid) ? Dil.Sec("evet", "yes") : Dil.Sec("hayır", "no")));
            if (b?.Ortam is not { } o) r.Add((Dil.Sec("  Proxy ayarı", "  Proxy settings"), Dil.Sec("okunamadı", "could not read")));
            else
            {
                string Deger(string ad) => !o.TryGetValue(ad, out var v) || v.Length == 0 ? Dil.Sec("yok", "none") : BizimAdres(v, port) ? "Altıgeçit Lite" : Dil.Sec("BAŞKA ADRES", "DIFFERENT ADDRESS");
                r.Add(("  HTTPS_PROXY / ALL_PROXY", $"{Deger("HTTPS_PROXY")} / {Deger("ALL_PROXY")}"));
                r.Add(("  NO_PROXY", !o.TryGetValue("NO_PROXY", out var n) ? Dil.Sec("yok", "none") : NoProxyKapsar(n, GuncellemeAdresi) ? string.Format(Dil.Sec("{0} KAPSANIYOR", "{0} MATCHED"), GuncellemeAdresi.ToUpperInvariant()) : Dil.Sec("sorunsuz", "OK")));
                if (o.ContainsKey("REQUEST_METHOD")) r.Add(("  REQUEST_METHOD", Dil.Sec("VAR", "PRESENT")));
                var deger = Degerlendir(o, port);
                r.Add((Dil.Sec("  Proxy ayarı", "  Proxy settings"), (deger.Tamam ? "" : Dil.Sec("SORUN: ", "ISSUE: ")) + deger.Aciklama));
            }
            r.Add((Dil.Sec("  Gözlenen bağlantı", "  Observed connection"), Istatistik.GuncelleyiciOzeti(s.Pid, s.Baslama)));
            r.Add((Dil.Sec("  Güncelleme sonucu", "  Update result"), GuncellemeSonucu(oturumlar, s, analar.Where(a => a.S != s).Select(a => a.S.Baslama).OfType<DateTime>(), paylasim)));
        }
        // Rapor arka planda hazırlanır: bu sırada yeni bir Discord açılıp eski süreç nesnesi kapatılmış olabilir.
        try
        {
            if (bizim is { } son)
                r.Add((Dil.Sec("Altıgeçit Lite'ın son açtığı", "Last launch by Lite"), (paylasim ? "" : $"PID {son.Id}, ") + (son.HasExited
                    ? string.Format(Dil.Sec("{0:0} sn sonra kapandı", "closed after {0:0} s"), (son.ExitTime - son.StartTime).TotalSeconds) : Dil.Sec("çalışıyor", "running"))));
        }
        catch (InvalidOperationException) { r.Add((Dil.Sec("Altıgeçit Lite'ın son açtığı", "Last launch by Lite"), Dil.Sec("şu anda yeniden açılıyor", "restarting"))); }
        return r;
    }

    // Çalışan bir Discord'un güncelleme sonucu, Discord'un kendi güncelleyici günlüğünden. Günlük oturumu bu süreçle eşleşmezse ya da
    // eşleşme belirsizse (başka bir asıl Discord da o arada açılmış) kesin sonuç yazılmaz; son bilinen sonuç "önceki" olarak ayrı yazılır.
    static string GuncellemeSonucu(List<DiscordKaydi.Oturum>? oturumlar, Surecim s, IEnumerable<DateTime> digerleri, bool paylasim)
    {
        if (oturumlar == null) return Dil.Sec("bilinmiyor (Discord'un kaydı okunamadı)", "unknown (could not read Discord’s log)");
        string aile = s.Aile == Yapi.Phoenix ? "PHOENIX" : "APP";
        string Once() => DiscordKaydi.EnSon(oturumlar, aile) is { } once ? string.Format(Dil.Sec(" (önceki: {0})", " (previous: {0})"), Yaz(once, paylasim)) : "";
        if (s.Baslama is not DateTime bas) return Dil.Sec("bilinmiyor (açılış zamanı okunamadı)", "unknown (could not read start time)") + Once();
        var (ot, belirsiz) = DiscordKaydi.Eslestir(oturumlar, bas, digerleri);
        if (belirsiz) return Dil.Sec("belirsiz: güncelleyici kaydı, o arada açılan başka bir Discord'a da ait olabilir", "ambiguous, the updater log may belong to another Discord instance started around the same time") + Once();
        if (ot == null && DiscordKaydi.EnSon(oturumlar, aile) != null)
            return Dil.Sec("bilinmiyor (bu açılışla eşleşen kayıt yok)", "unknown (no matching log entry for this launch)") + Once();
        return ot != null && DiscordKaydi.Durum(ot, aile) is { } d ? Yaz(d, paylasim) : Dil.Sec("bilinmiyor", "unknown") + Once();
    }

    static bool BizimMi(int pid)
    {
        try { return bizim is { HasExited: false } p && p.Id == pid; }
        catch (InvalidOperationException) { return false; } // o anda yenisi açılıyor
    }

    static string Yaz(DiscordKaydi.Sonuc d, bool paylasim)
    {
        string ozet = paylasim ? d.OzetPaylasim : d.Ozet;
        return $"{d.Zaman:dd.MM HH:mm:ss} " + (d.Basarili switch { true => ozet, false => string.Format(Dil.Sec("BAŞARISIZ, {0}", "FAILED, {0}"), ozet), null => ozet })
            + (d.Deneme is int n ? string.Format(Dil.Sec(", {0}. deneme", ", attempt {0}"), n) : "");
    }
}
