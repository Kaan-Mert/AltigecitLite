// Discord'un kendi kayıtlarını okur (yalnızca okur):
// - Güncelleyici kaydı (%APPDATA%\discord\logs\Discord_updater_rCURRENT.log): güncelleme denetiminin ve kurulumunun sonucu.
// - Başlatıcı kaydı (%LOCALAPPDATA%\Discord\updater_launcher.log): Discord'un başlatıcısının en son hangi yapıyı (klasik ya da
//   Phoenix) seçtiği.
// Kişisel bilgi alınmaz: kurulum kimliği (install_id), adresler ve ham satırlar tutulmaz; yalnızca zaman, yapı, sonuç, hata türü.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

static class DiscordKaydi
{
    // Testler değiştirir.
    public static string GuncelleyiciYolu = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "logs", "Discord_updater_rCURRENT.log");

    public enum Tur { Istek, Guncel, Tamam, Kurulum, Hata }
    // Aile: APP ya da PHOENIX. "?": satır yapı adı taşımıyor ve o an birden fazla yapının isteği sonuç bekliyordu; hangisine ait
    // olduğu belli değil (Adaylar). AyrintiPaylasim: paylaşılan özette yazılabilecek hâli (tanımsız hata türü genel etikete iner).
    public sealed record Olay(DateTime Zaman, string Aile, Tur Tur, string Ayrinti, int? Deneme, string[]? Adaylar = null, string? AyrintiPaylasim = null);
    public sealed record Oturum(DateTime Baslangic, List<Olay> Olaylar);

    // Bir yapının (APP ya da PHOENIX) bir oturumdaki son durumu. Suruyor: kurulum adımları başlamış, sonucu yazılmamış.
    public sealed record Sonuc(string Aile, DateTime Zaman, bool? Basarili, string Ozet, int? Deneme, bool Suruyor, string OzetPaylasim);

    static readonly Regex satirDeseni = new(
        @"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d(?:\.\d+)?) ([+-]\d\d:\d\d)\] (\w+)\s+\[[^\]]+\]: (.*)$", RegexOptions.Compiled);

    // Kaydın son kısmını okur. Discord dosyayı açık tuttuğu için paylaşımlı açılır. Okunamazsa null.
    public static List<Oturum>? Oku(string? yol = null, int enFazlaBayt = 2 << 20)
    {
        yol ??= GuncelleyiciYolu;
        try
        {
            using var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long bas = Math.Max(0, f.Length - enFazlaBayt);
            f.Seek(bas, SeekOrigin.Begin);
            using var r = new StreamReader(f, Encoding.UTF8);
            var satirlar = r.ReadToEnd().Split('\n').AsEnumerable();
            if (bas > 0) satirlar = satirlar.Skip(1); // ortadan başlayan ilk satır yarım
            return Ayristir(satirlar);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Yapı adı taşımayan satırlar (Already up to date, Update to latest complete, adsız kurulum ve hata satırları) sonuç bekleyen
    // isteğe yazılır. Bir istek, o yapıya yazılan "Update to latest complete" ya da hatayla biter (güncelleyici yeniden denerken
    // yeni bir istek satırı yazar). Yapı adlı bir kurulum satırından sonra o kurulumun adsız kurulum ve hata satırları o yapıya aittir;
    // kurulmakta olan yapı "Already up to date" diyemez. "complete" ise bekleyen herhangi bir isteğin olabilir. Bunlardan sonra birden
    // fazla aday kalıyorsa satır "?" olur: hangisine ait olduğu tahmin edilmez. Belirsizlik bu kurallarla aday teke inince ya da yeni bir oturumla biter.
    public static List<Oturum> Ayristir(IEnumerable<string> satirlar)
    {
        var oturumlar = new List<Oturum>();
        Oturum? o = null;
        string aile = "?";
        string? kurulan = null;
        var bekleyen = new List<string>();
        (string Aile, string[]? Adaylar) Sec(List<string> adaylar) =>
            adaylar.Count > 1 ? ("?", adaylar.ToArray()) : (adaylar.Count == 1 ? adaylar[0] : aile, null);
        (string Aile, string[]? Adaylar) Hedef() => kurulan != null ? (kurulan, null) : Sec(bekleyen);
        // "complete" satırı: kurulum sürerken öbür yapının isteği de bekliyorsa ikisinden birinin olabilir ("Already up to date"in hemen
        // ardından da "complete" gelir). O zaman kurulan yapı bitti sayılmaz.
        (string Aile, string[]? Adaylar) Biten() => Sec(kurulan == null || bekleyen.Contains(kurulan) ? bekleyen : [.. bekleyen, kurulan]);
        void Bitti(string a)
        {
            bekleyen.Remove(a);
            if (kurulan == a) kurulan = null;
        }
        foreach (string ham in satirlar)
        {
            var m = satirDeseni.Match(ham.TrimEnd('\r'));
            if (!m.Success) continue; // yarım ya da bozuk satır
            if (!DateTimeOffset.TryParseExact($"{m.Groups[1].Value} {m.Groups[2].Value}", ["yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", "yyyy-MM-dd HH:mm:ss zzz"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var zaman)) continue;
            DateTime z = zaman.LocalDateTime;
            string mesaj = m.Groups[4].Value;
            if (mesaj.StartsWith("Logging initialized", StringComparison.Ordinal))
            {
                oturumlar.Add(o = new Oturum(z, []));
                aile = "?";
                kurulan = null;
                bekleyen.Clear();
                continue;
            }
            if (o == null) continue; // günlüğün başı kesikse ilk oturumun yarısı atlanır
            if (Regex.Match(mesaj, @"^Requesting manifest for HostIdentifier \{ name: (\w+)") is { Success: true } istek)
            {
                aile = istek.Groups[1].Value;
                if (!bekleyen.Contains(aile)) bekleyen.Add(aile);
                o.Olaylar.Add(new(z, aile, Tur.Istek, "", null));
            }
            else if (mesaj.StartsWith("Already up to date", StringComparison.Ordinal))
            {
                var (a, aday) = Sec(bekleyen.Where(x => x != kurulan).ToList());
                o.Olaylar.Add(new(z, a, Tur.Guncel, Dil.Sec("güncel", "up to date"), null, aday));
            }
            else if (mesaj.StartsWith("Update to latest complete", StringComparison.Ordinal))
            {
                var (a, aday) = Biten();
                o.Olaylar.Add(new(z, a, Tur.Tamam, Dil.Sec("tamamlandı", "completed"), null, aday));
                if (aday == null) Bitti(a);
            }
            // "Requesting installation of module" kurulum izi değil: Discord onu her açılışta zaten kurulu modüller için de yazıyor, bitişi de
            // yok. Gerçek kurulum "Preparing" ve "to be installed" yazar.
            else if (Regex.Match(mesaj, @"^(Host|Module) to be installed|^Preparing installation tasks|^Finishing pending installation") is { Success: true })
            {
                var (a, aday) = Regex.Match(mesaj, @"name: (\w+)") is { Success: true } ad ? (aile = kurulan = ad.Groups[1].Value, null) : Hedef();
                o.Olaylar.Add(new(z, a, Tur.Kurulum, Dil.Sec("kuruluyor", "installing"), null, aday));
            }
            else if (m.Groups[3].Value == "ERROR" && Regex.Match(mesaj, @"^Failed (\d+):") is { Success: true } hata)
            {
                var (a, aday) = Regex.Match(mesaj, @"/distributions/(\w+)/") is { Success: true } d ? (d.Groups[1].Value.ToUpperInvariant(), null) : Hedef();
                var (tur, paylasim) = HataTuru(mesaj);
                o.Olaylar.Add(new(z, a, Tur.Hata, tur, int.Parse(hata.Groups[1].Value, CultureInfo.InvariantCulture), aday, paylasim));
                if (aday == null) Bitti(a);
            }
        }
        return oturumlar;
    }

    // Rust'ın ve reqwest'in hata türü adları: paylaşılan özette olduğu gibi yazılabilir. Başka bir ad genel etikete iner.
    static readonly HashSet<string> bilinenTurler =
    [
        "NotFound", "PermissionDenied", "ConnectionRefused", "ConnectionReset", "HostUnreachable", "NetworkUnreachable", "ConnectionAborted",
        "NotConnected", "AddrInUse", "AddrNotAvailable", "NetworkDown", "BrokenPipe", "AlreadyExists", "WouldBlock", "InvalidInput",
        "InvalidData", "TimedOut", "WriteZero", "Interrupted", "Unsupported", "UnexpectedEof", "OutOfMemory", "Other",
        "Builder", "Redirect", "Status", "Body", "Decode", "Upgrade", "Connect", "Timeout",
    ];

    // Hata satırından yalnızca türü çıkar (adres ve kimlik değil). Paylasim: tanımsız tür adı yerine genel etiket.
    public static (string Yerel, string Paylasim) HataTuru(string mesaj)
    {
        if (mesaj.Contains("TunnelUnsuccessful")) return Ikisi(Dil.Sec("proxy tüneli kurulamadı (TunnelUnsuccessful)", "proxy tunnel failed (TunnelUnsuccessful)"));
        if (mesaj.Contains("-2146762487")) return Ikisi(Dil.Sec("sertifikaya güvenilmedi (sahte DNS ya da araya giren program olabilir)", "certificate not trusted (possibly a false DNS response or an intercepting app)"));
        string? tur = Regex.Matches(mesaj, @"kind: (\w+)").Select(x => x.Groups[1].Value).LastOrDefault(x => x != "Request" && x != "Uncategorized");
        return tur switch
        {
            "ConnectionReset" => Ikisi(Dil.Sec("bağlantı sıfırlandı (ConnectionReset)", "connection reset (ConnectionReset)")),
            "TimedOut" => Ikisi(Dil.Sec("zaman aşımı (TimedOut)", "timed out (TimedOut)")),
            "ConnectionRefused" => Ikisi(Dil.Sec("bağlantı reddedildi (ConnectionRefused)", "connection refused (ConnectionRefused)")),
            "ConnectionAborted" => Ikisi(Dil.Sec("bağlantı koptu (ConnectionAborted)", "connection aborted (ConnectionAborted)")),
            null => Ikisi(mesaj.Contains("Connect") ? Dil.Sec("bağlantı hatası", "connection error") : Dil.Sec("bilinmeyen hata", "unknown error")),
            _ when bilinenTurler.Contains(tur) => Ikisi(tur),
            _ => (tur, Dil.Sec("tanımsız bir hata türü", "unrecognized error type")),
        };
        static (string, string) Ikisi(string s) => (s, s);
    }

    // Çalışan asıl Discord'un oturumu: o süreç açıldıktan SONRA başlayan ilk oturum. Kapatılmış bir önceki Discord'un oturumu
    // ondan önce başlamıştır (aynı saniyede bile). Bu süreç ile o oturum arasında başka bir asıl Discord da açıldıysa (digerleri)
    // oturum onunki de olabilir: belirsiz. Bulunamazsa (null, false).
    public static (Oturum? Oturum, bool Belirsiz) Eslestir(List<Oturum> oturumlar, DateTime surecBaslangici, IEnumerable<DateTime> digerleri)
    {
        var o = oturumlar.Where(x => x.Baslangic >= surecBaslangici).MinBy(x => x.Baslangic);
        if (o == null) return (null, false);
        return digerleri.Any(d => d >= surecBaslangici && d <= o.Baslangic) ? (null, true) : (o, false);
    }

    // Bir oturumda bir yapının son durumu. Denetim, kurulum ve sonuç ayrı aşamalar: "güncelleme kuruldu" yalnızca kurulum adımı
    // görüldüyse; ne kurulum ne "güncel" görüldüyse "denetim tamamlandı". Bu yapıya ait olabilecek belirsiz satırlar kesin sonuç vermez.
    public static Sonuc? Durum(Oturum o, string aile)
    {
        Sonuc? s = null;
        bool guncel = false, kurulum = false;
        Sonuc Yeni(DateTime z, bool? b, string ozet, int? deneme, bool suruyor, string? paylasim = null) =>
            new(aile, z, b, ozet, deneme, suruyor, paylasim ?? ozet);
        foreach (var e in o.Olaylar)
        {
            if (e.Aile == "?" && e.Adaylar?.Contains(aile) == true)
            {
                if (e.Tur == Tur.Tamam && guncel && !kurulum) continue; // zaten "güncel": hangisinin olursa olsun değişmez
                // Kurulum satırıysa ve bu yapıya ait olabilirse korumak için "sürüyor" sayılır; öncesi sürüyorduysa öyle kalır.
                s = Yeni(e.Zaman, null, Dil.Sec("sonuç hangi yapıya ait belli değil (iki yapı aynı anda denetleniyordu)", "ambiguous result (both clients were being checked at once)"), null, e.Tur == Tur.Kurulum || s?.Suruyor == true);
                continue;
            }
            if (e.Aile != aile) continue;
            switch (e.Tur)
            {
                case Tur.Istek: guncel = kurulum = false; s = Yeni(e.Zaman, null, Dil.Sec("denetleniyor", "checking"), null, false); break;
                case Tur.Guncel: guncel = true; s = Yeni(e.Zaman, true, Dil.Sec("güncel", "up to date"), null, false); break;
                case Tur.Kurulum: kurulum = true; s = Yeni(e.Zaman, null, Dil.Sec("güncelleme kuruluyor", "installing update"), null, true); break;
                case Tur.Tamam: s = Yeni(e.Zaman, true, kurulum ? Dil.Sec("güncelleme kuruldu", "update installed") : guncel ? Dil.Sec("güncel", "up to date") : Dil.Sec("denetim tamamlandı", "check completed"), null, false); break;
                case Tur.Hata: s = Yeni(e.Zaman, false, e.Ayrinti, e.Deneme, false, e.AyrintiPaylasim); break;
            }
        }
        return s;
    }

    // Son 'tazelik' içinde kurulumu başlamış ama sonucu yazılmamış yapı (APP ya da PHOENIX); yoksa null. Bütün oturumlara bakılır ve
    // her yapı için o yapıya ait (ya da ait olabilecek) en son durum esas alınır: bir yapının yeni oturumu öbürünün kurulumunu bitirmez.
    // calisandan: çalışan en eski Discord'un açılışı. Güncelleyici Discord'un içinde çalışır: ondan önceki iz, kapanmış bir Discord'un
    // yarım kalan kurulumudur ve sayılmaz (Discord kurulum sürerken kapatılınca "complete" hiç yazılmıyor).
    public static string? SurenKurulum(List<Oturum> oturumlar, DateTime simdi, TimeSpan tazelik, DateTime calisandan = default)
    {
        foreach (string aile in new[] { "APP", "PHOENIX" })
            if (oturumlar.Select(o => Durum(o, aile)).OfType<Sonuc>().MaxBy(s => s.Zaman) is { Suruyor: true } d
                && simdi - d.Zaman < tazelik && d.Zaman >= calisandan)
                return aile;
        return null;
    }

    // Herhangi bir oturumda en son görülen sonuç (eşleşme yoksa "önceki sonuç" olarak gösterilir).
    public static Sonuc? EnSon(List<Oturum> oturumlar, string aile) =>
        oturumlar.Select(o => Durum(o, aile)).OfType<Sonuc>().MaxBy(s => s.Zaman);

    // Başlatıcının en son seçtiği yapı ve kaydın son yazılma zamanı. Bu yalnızca geçmişteki bir seçimdir.
    public static (string Klasor, DateTime Zaman)? BaslaticiSecimi(string yol)
    {
        try
        {
            if (!File.Exists(yol)) return null;
            string? son = null;
            using (var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f))
                for (string? s; (s = r.ReadLine()) != null;)
                    if (Regex.Match(s, @"^selected (.+?) from ") is { Success: true } m) son = m.Groups[1].Value;
            return son == null ? null : (Path.GetFileName(son.TrimEnd('\\', '/')), File.GetLastWriteTime(yol));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
