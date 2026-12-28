// Tanılama sekmesi için bağlantı sayaçları, yalnızca bellekte; Altıgeçit Lite kapanınca silinir.
// Tutulan: site adı, bağlantıyı açan programın adı, sayılar ve son sorun. İçerik, tam adres ya da zaman çizelgesi tutulmaz.
// Güncelleyici adresi için ayrıca süreç başına (PID ve açılış zamanı) sayaç tutulur: Tanılama, çalışan Discord'un altında yalnızca
// o sürecin kendi bağlantılarını gösterir; kapanmış eski bir sürecin bağlantıları ya da geç gelen kapanışı yeni sürece yazılmaz.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

static class Istatistik
{
    public sealed class Sayac
    {
        // Baglanti: gelen istek. Acik: şu an açık olan. Yanit: sunucu TLS el sıkışmasına başladı.
        // IkiYon12 / IkiYon13 / IkiYonBilinmeyen: TLS kayıtları iki yönde tam olarak görüldü. TLS 1.2: ChangeCipherSpec'ten sonra
        //   el sıkışma kaydı iki yönde. TLS 1.3 ve sürümü belirlenemeyen: programın şifreli kaydından sonra sunucudan şifreli kayıt.
        //   Bu bir gözlem: uç noktaların el sıkışmasını kabul ettiğini göstermez (TLS 1.3'te sunucunun reddi de şifreli gider).
        // Kapanışta her bağlantı en fazla bir sonuca eklenir: ErkenKesildi (sunucu tarafı ya da sunucu uyarısı), Birakildi (program
        // uyarıyla ya da uyarısız bıraktı), Bilinmiyor (dışarıdan anlaşılamadı), SonradanKesildi (kayıtlar iki yönde görüldükten sonra RST).
        // EksikIlk: program ilk TLS mesajını göndermedi ya da bitirmedi. Basarisiz: sunucuya bağlanılamadı ya da cevap yok.
        public int Baglanti, Acik, Yanit, IkiYon12, IkiYon13, IkiYonBilinmeyen, ErkenKesildi, Birakildi, Bilinmiyor, SonradanKesildi, EksikIlk, Basarisiz;
        public DateTime Son;
        public string? Tls;
        public Dil.Metin? SonSorun;
        public KaynakTuru TurKodu { get; init; }

        public void TlsTamam(bool? tls13)
        {
            if (tls13 == false) IkiYon12++;
            else if (tls13 == true) IkiYon13++;
            else IkiYonBilinmeyen++;
        }

        public int Sorunlu => ErkenKesildi + Birakildi + Basarisiz + EksikIlk;

        public void Ekle(Sayac x)
        {
            Baglanti += x.Baglanti; Acik += x.Acik; Yanit += x.Yanit; IkiYon12 += x.IkiYon12; IkiYon13 += x.IkiYon13;
            IkiYonBilinmeyen += x.IkiYonBilinmeyen; ErkenKesildi += x.ErkenKesildi; Birakildi += x.Birakildi; Bilinmiyor += x.Bilinmiyor;
            SonradanKesildi += x.SonradanKesildi; EksikIlk += x.EksikIlk; Basarisiz += x.Basarisiz;
            if (x.Son >= Son)
            {
                Son = x.Son;
                if (x.SonSorun != null) SonSorun = x.SonSorun;
            }
            if (x.Tls != null && Tls?.Split(", ").Contains(x.Tls) != true) Tls = Tls == null ? x.Tls : $"{Tls}, {x.Tls}";
        }
    }

    // Bağlantıyı açan program. Ad: yerel adı ("Discord ana süreç", "msedge.exe"). Paylasim: paylaşılabilir adı (izinli etiketlerden
    // biri ya da "başka bir program"). Pid ve Baslama: süreç kimliği; bilinmiyorsa 0 ve null.
    public sealed record KaynakBilgisi(string YerelKod, KaynakTuru TurKodu, int Pid, DateTime? Baslama)
    {
        public static readonly KaynakBilgisi Bilinmiyor = new("", default, 0, null);
        // Çevrilen süreç adları sayaç anahtarı değildir. Yerel özel adları ayrı tut.
        internal string SabitAd => TurKodu.Kod is Tur.Diger or Tur.KlasordeDiger or Tur.Yardimci ? YerelKod : "";
        public string Ad => TurKodu.YerelAd(SabitAd);
        public string Paylasim => TurKodu.Etiket;
        public override string ToString() => Ad;
    }

    // Bir bağlantının yazıldığı sayaçlar: site ve program toplamı, güncelleyici adresiyse ayrıca o sürecin kendi sayacı.
    public sealed class Sayaclar(Sayac ana, Sayac? surec)
    {
        public Sayac Ana => ana;
        public Sayac? Surec => surec;
    }

    const int EnFazla = 300, EnFazlaSurec = 32;
    static readonly ConcurrentDictionary<(string Host, string Kaynak, KaynakTuru TurKodu), Sayac> sayaclar = new();
    static readonly ConcurrentDictionary<(int Pid, DateTime? Baslama, string Ad, KaynakTuru Tur), Sayac> guncelleyici = new();
    // Genel tablodan oturum boyunca silme yapılmaz. Dolu durumunda Count ve
    // ekleme kilidine girilmez. Son ekleme görünür olduktan sonra tekrar ara.
    static volatile bool tabloDolu;
    static long ozetDisi;
    static readonly Lock agKilidi = new();
    static int agDegisikligi;
    static DateTime? sonAgDegisikligi;

    static Sayac GenelSayac(string host, KaynakBilgisi k)
    {
        var anahtar = (host, k.SabitAd, k.TurKodu);
        bool dolu = tabloDolu;
        if (sayaclar.TryGetValue(anahtar, out var kayit)) return kayit;
        if (!dolu)
        {
            lock (sayaclar)
            {
                if (sayaclar.TryGetValue(anahtar, out kayit)) return kayit;
                if (!tabloDolu)
                {
                    sayaclar[anahtar] = kayit = new Sayac { TurKodu = k.TurKodu };
                    tabloDolu = sayaclar.Count >= EnFazla;
                    return kayit;
                }
            }
        }
        Interlocked.Increment(ref ozetDisi);
        return new Sayac();
    }

    public static Sayaclar Al(string host, KaynakBilgisi k)
    {
        var ana = GenelSayac(host, k);
        Sayac? surec = null;
        if (host == Discord.GuncellemeAdresi)
        {
            lock (guncelleyici)
                if (guncelleyici.Count >= EnFazlaSurec && !guncelleyici.ContainsKey((k.Pid, k.Baslama, k.SabitAd, k.TurKodu)))
                    foreach (var eski in guncelleyici.OrderBy(x => x.Value.Son).Take(guncelleyici.Count - EnFazlaSurec + 1).ToList())
                        guncelleyici.TryRemove(eski.Key, out _);
            surec = guncelleyici.GetOrAdd((k.Pid, k.Baslama, k.SabitAd, k.TurKodu), _ => new Sayac { TurKodu = k.TurKodu });
        }
        return new(ana, surec);
    }

    // Testler ve süreç kimliği bilinmeyen kaynaklar için.
    public static Sayaclar Al(string host, string kaynak) => Al(host, new KaynakBilgisi(kaynak, new(Tur.Diger), 0, null));

    public static void Kaydet(Sayaclar s, Action<Sayac> degistir)
    {
        Kaydet(s.Ana, degistir);
        if (s.Surec != null) Kaydet(s.Surec, degistir);
    }

    static void Kaydet(Sayac s, Action<Sayac> degistir)
    {
        lock (s)
        {
            degistir(s);
            s.Son = DateTime.Now;
        }
    }

    public static List<(string Host, string Kaynak, Sayac S)> Hepsi() => sayaclar.Select(k => (k.Key.Host, k.Key.TurKodu.YerelAd(k.Key.Kaynak), k.Value)).ToList();

    // --- Paylaşılan özet: program ve adres adları yalnızca bilinen kümelerden.

    // Yerel dosya adı ve komut satırı yalnızca yerel ayrıntıda kullanılabilir.
    public enum Tur { Bilinmiyor, Diger, KlasordeDiger, Baslatici, Guncelleme, Update, Istemci,
        Ana, Ag, Renderer, Gpu, Utility, Crashpad, Yardimci }

    public readonly record struct KaynakTuru(Tur Kod, bool Phoenix = false)
    {
        internal string YerelAd(string kod) => Kod switch
        {
            Tur.Diger or Tur.KlasordeDiger => kod,
            Tur.Yardimci => string.Format(Dil.Sec("{0} {1} süreci", "{0} {1} process"),
                Phoenix ? "Discord (Phoenix)" : "Discord", kod),
            _ => Etiket
        };
        public string Etiket
        {
            get
            {
                string ad = Phoenix ? "Discord (Phoenix)" : "Discord";
                return Kod switch
                {
                    Tur.Bilinmiyor => Dil.Sec("bilinmiyor", "unknown"),
                    Tur.KlasordeDiger => Dil.Sec("Discord klasöründe başka bir program", "another program in the Discord folder"),
                    Tur.Baslatici => Dil.Sec("Discord başlatıcısı", "Discord launcher"),
                    Tur.Guncelleme => Dil.Sec("Discord güncelleme başlatıcısı", "Discord update launcher"),
                    Tur.Update => "Discord Update.exe",
                    Tur.Istemci => ad,
                    Tur.Ana => string.Format(Dil.Sec("{0} ana süreç", "{0} main process"), ad),
                    Tur.Ag => string.Format(Dil.Sec("{0} ağ süreci", "{0} network process"), ad),
                    Tur.Renderer => string.Format(Dil.Sec("{0} renderer süreci", "{0} renderer process"), ad),
                    Tur.Gpu => string.Format(Dil.Sec("{0} gpu-process süreci", "{0} GPU process"), ad),
                    Tur.Utility => string.Format(Dil.Sec("{0} utility süreci", "{0} utility process"), ad),
                    Tur.Crashpad => string.Format(Dil.Sec("{0} crashpad-handler süreci", "{0} crash handler"), ad),
                    Tur.Yardimci => Dil.Sec("Discord yardımcı süreci", "Discord helper process"),
                    _ => Dil.Sec("başka bir program", "another program")
                };
            }
        }
    }

    // Paylaşımda adıyla yazılabilen Discord adresleri (gözlenenler). Bilinen bir sitenin başka bir alt adı "*.<site>" olarak gruplanır.
    static readonly HashSet<string> bilinenAdresler =
    [
        Discord.GuncellemeAdresi, "gateway.discord.gg", "cdn.discordapp.com", "media.discordapp.net", "status.discord.com",
        "latency.discord.media", "dl.discordapp.net", "remote-auth-gateway.discord.gg", "ptb.discord.com", "canary.discord.com",
    ];

    // Paylaşımda yazılacak adres: listedeki sitenin kendisi ya da bilinen bir adres olduğu gibi, listedeki sitenin başka bir alt adı
    // "*.<site>"; listede olmayan (kullanıcının eklediği) site null (yalnızca sayısı yazılır).
    public static string? PaylasilabilirAdres(string host, IReadOnlyCollection<string> bilinenSiteler)
    {
        if (bilinenSiteler.Contains(host) || bilinenAdresler.Contains(host)) return host;
        string? ust = bilinenSiteler.Where(s => s != "*" && host.EndsWith("." + s, StringComparison.Ordinal)).MaxBy(s => s.Length);
        return ust == null ? null : "*." + ust;
    }

    // Tanılama'nın bağlantı bölümü. paylasim: adresler ve programlar paylaşılabilir adlarıyla, aynı adla birleşenler toplanarak;
    // kullanıcının eklediği siteler yalnızca sayı olarak. Yerel görünümde her şey kendi adıyla.
    public static List<string> BaglantiSatirlari(bool paylasim, IReadOnlyCollection<string> bilinenSiteler, int enFazla = 14)
    {
        var hepsi = new List<(string Host, string Kaynak, Sayac S)>();
        int gizliAdres = 0;
        if (!paylasim)
            foreach (var (h, k, s) in Hepsi()) lock (s) { var c = new Sayac { TurKodu = s.TurKodu }; c.Ekle(s); hepsi.Add((h, k, c)); }
        else
        {
            var gizli = new HashSet<string>();
            var gruplar = new Dictionary<(string Adres, KaynakTuru Tur), Sayac>();
            foreach (var (h, _, s) in Hepsi())
            {
                if (PaylasilabilirAdres(h, bilinenSiteler) is not string adres) { gizli.Add(h); continue; }
                var anahtar = (adres, s.TurKodu);
                if (!gruplar.TryGetValue(anahtar, out var t)) gruplar[anahtar] = t = new Sayac();
                lock (s) t.Ekle(s);
            }
            gizliAdres = gizli.Count;
            hepsi = gruplar.Select(g => (g.Key.Adres, g.Key.Tur.Etiket, g.Value)).ToList();
        }
        if (hepsi.Count == 0 && gizliAdres == 0) return [Dil.Sec("  Henüz bağlantı yok.", "  No connections yet.")];
        var r = new List<string>();
        long disarida = Interlocked.Read(ref ozetDisi);
        if (disarida > 0) r.Add(string.Format(Dil.Sec("  {0} hedef ve program çifti sınırına ulaşıldı. {1} bağlantı bu özete dahil değil.", "  Reached the limit of {0} destination and program pairs. Connections excluded from this summary: {1}."), EnFazla, disarida));
        int gosterilen = 0, fazla = 0;
        foreach (var (host, kaynak, s) in hepsi.OrderByDescending(b => b.Host == Discord.GuncellemeAdresi).ThenByDescending(b => b.S.Son))
        {
            if (gosterilen == enFazla) { fazla++; continue; }
            gosterilen++;
            r.Add($"  {host}  ← {kaynak}");
            r.Add(string.Format(Dil.Sec("      {0} bağlantı", "      connections: {0}"), s.Baglanti) + (s.Acik > 0 ? string.Format(Dil.Sec(" ({0} açık)", " ({0} open)"), s.Acik) : "") + string.Format(Dil.Sec(", {0}, son {1:HH:mm:ss}", ", {0}, last {1:HH:mm:ss}"), TlsOzeti(s), s.Son));
            var sorunlar = new List<string>();
            if (s.ErkenKesildi > 0) sorunlar.Add(string.Format(Dil.Sec("{0} sunucu tarafında bitti", "ended on server side: {0}"), s.ErkenKesildi));
            if (s.Birakildi > 0) sorunlar.Add(string.Format(Dil.Sec("{0} program bitirdi", "ended by app: {0}"), s.Birakildi));
            if (s.SonradanKesildi > 0) sorunlar.Add(string.Format(Dil.Sec("{0} sonradan kesildi", "interrupted later: {0}"), s.SonradanKesildi));
            if (s.Basarisiz > 0) sorunlar.Add(string.Format(Dil.Sec("{0} kurulamadı", "failed to connect: {0}"), s.Basarisiz));
            if (s.EksikIlk > 0) sorunlar.Add(string.Format(Dil.Sec("{0} ilk TLS mesajı eksik", "missing initial TLS message: {0}"), s.EksikIlk));
            if (s.Bilinmiyor > 0) sorunlar.Add(string.Format(Dil.Sec("{0} sonucu bilinmiyor", "unknown outcome: {0}"), s.Bilinmiyor));
            if (sorunlar.Count > 0) r.Add($"      {string.Join(", ", sorunlar)}" + (s.SonSorun != null ? string.Format(Dil.Sec("; son: {0}", ", last: {0}"), s.SonSorun) : ""));
        }
        if (fazla > 0) r.Add(string.Format(Dil.Sec("  ... ve {0} kayıt daha", "  ... plus {0} more entries"), fazla));
        if (gizliAdres > 0) r.Add(string.Format(Dil.Sec("  ... ve kullanıcının eklediği {0} adres (adları paylaşılmıyor)", "  ... plus {0} custom addresses (names omitted)"), gizliAdres));
        return r;
    }

    // "TLS 1.3: 2 iki yönde şifreli kayıt" gibi. Hiçbiri yoksa ve sunucu yanıt verdiyse sürümüyle "iki yönlü kayıt yok".
    public static string TlsOzeti(Sayac s)
    {
        var p = new List<string>();
        if (s.IkiYon12 > 0) p.Add(string.Format(Dil.Sec("TLS 1.2: {0} el sıkışma kaydı iki yönde", "TLS 1.2 handshake records in both directions: {0}"), s.IkiYon12));
        if (s.IkiYon13 > 0) p.Add(string.Format(Dil.Sec("TLS 1.3: {0} iki yönde şifreli kayıt", "TLS 1.3 encrypted records in both directions: {0}"), s.IkiYon13));
        if (s.IkiYonBilinmeyen > 0) p.Add(string.Format(Dil.Sec("TLS sürümü bilinmiyor: {0} iki yönde şifreli kayıt", "encrypted records in both directions, unknown TLS version: {0}"), s.IkiYonBilinmeyen));
        return p.Count > 0 ? string.Join(", ", p) : Dil.Sec("iki yönlü TLS kaydı yok", "no two-way TLS records") + (s.Tls != null ? $" (TLS {s.Tls})" : "");
    }

    // Çalışan bir Discord sürecinin güncelleyici adresine bağlantıları: yalnızca o sürecin kendisi (PID ve açılış zamanı aynı).
    // Başka süreçlerden (başlatıcı, Phoenix'in diğer süreçleri, kaynağı belirlenemeyen) bu süreç açıldıktan sonra görülen bağlantılar
    // ayrıca sayılır ama bu oturuma yazılmaz: ilişkileri doğrulanmadı. Bağlantı görülmemesi "doğrudan bağlanıyor" demek değildir;
    // görülmesi de güncellemenin bittiğini göstermez.
    public static string GuncelleyiciOzeti(int pid, DateTime? baslama)
    {
        var liste = guncelleyici.ToArray();
        bool Bu((int Pid, DateTime? Baslama, string, KaynakTuru) k) => baslama != null && k.Pid == pid && k.Baslama == baslama;
        var toplam = new Sayac();
        foreach (var x in liste.Where(x => Bu(x.Key))) lock (x.Value) toplam.Ekle(x.Value);
        int baska = 0;
        foreach (var x in liste.Where(x => !Bu(x.Key) && (baslama == null || x.Value.Son >= baslama))) lock (x.Value) baska += x.Value.Baglanti;
        string ek = baska > 0 ? string.Format(Dil.Sec("; başka süreçlerden {0} bağlantı (bu oturuma ait olduğu doğrulanmadı)", ", connections from other processes: {0} (association with this session unconfirmed)"), baska) : "";
        if (toplam.Baglanti == 0) return string.Format(Dil.Sec("{0} bu Discord oturumunda henüz gözlenmedi", "{0} not yet observed in this Discord session"), Discord.GuncellemeAdresi) + ek;
        return string.Format(Dil.Sec("{0}: {1} bağlantı, {2}", "{0}: connections: {1}, {2}"), Discord.GuncellemeAdresi, toplam.Baglanti, TlsOzeti(toplam)) + (toplam.Sorunlu > 0 ? string.Format(Dil.Sec(", {0} sorunlu", ", issues: {0}"), toplam.Sorunlu) : "")
            + string.Format(Dil.Sec(", son {0:HH:mm:ss}", ", last {0:HH:mm:ss}"), toplam.Son) + ek;
    }

    public static void AgDegisti()
    {
        lock (agKilidi) { agDegisikligi++; sonAgDegisikligi = DateTime.Now; }
    }

    public static (int Adet, DateTime? Son) AgDegisiklikleri { get { lock (agKilidi) return (agDegisikligi, sonAgDegisikligi); } }

    // Bağlantıyı açan program. Bulunamazsa "bilinmiyor". Ad önbelleği PID ve açılış zamanıyla tutulur: PID başka bir programa
    // geçerse eski ad kullanılmaz.
    static readonly ConcurrentDictionary<(int Pid, DateTime? Baslama), (string Ad, KaynakTuru TurKodu)> adlar = new();

    public static KaynakBilgisi Kaynak(Socket istemci)
    {
        try
        {
            if (istemci.RemoteEndPoint is not IPEndPoint u || istemci.LocalEndPoint is not IPEndPoint biz
                || Surec.BaglantiSahibi(u, biz) is not int pid) return KaynakBilgisi.Bilinmiyor;
            using var h = Surec.Ac(pid, Surec.SinirliSorgu); // yalnızca sorgu izni: başka programların belleği için izin istenmez
            if (h == null || Surec.Yol(h) is not string yol) return KaynakBilgisi.Bilinmiyor;
            var baslama = Surec.Baslama(h);
            if (!adlar.TryGetValue((pid, baslama), out var ad))
            {
                if (adlar.Count > 256) adlar.Clear();
                adlar[(pid, baslama)] = ad = Adlandir(pid, yol);
            }
            return new(ad.Ad, ad.TurKodu, pid, baslama);
        }
        catch (Exception) { return KaynakBilgisi.Bilinmiyor; } // yalnızca tanılama: hiçbir hatası bağlantıyı koparmasın
    }

    // Yerel ad ve paylaşılabilir ad. Paylaşılabilir ad yalnızca bilinen etiketlerden: Discord klasörü dışındaki programlar "başka bir
    // program", Discord klasöründe tanınmayan bir program "Discord klasöründe başka bir program", bilinmeyen süreç türü "Discord
    // yardımcı süreci".
    static (string Ad, KaynakTuru TurKodu) Adlandir(int pid, string yol)
    {
        string ad = Path.GetFileName(yol);
        if (!Discord.IcindeMi(yol)) return (ad, new(Tur.Diger));
        bool phoenix = false;
        (string, KaynakTuru) Bilinen(Tur kod)
        {
            var tur = new KaynakTuru(kod, phoenix);
            return ("", tur);
        }
        if (ad.Equals("updater_bootstrap.exe", StringComparison.OrdinalIgnoreCase)) return Bilinen(Tur.Guncelleme);
        if (ad.Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return Bilinen(Tur.Update);
        if (!ad.Equals(Discord.ExeAdi, StringComparison.OrdinalIgnoreCase))
            return ($"Discord {Path.GetFileNameWithoutExtension(ad)}", new(Tur.KlasordeDiger));
        var aile = Discord.Aile(yol);
        if (aile == null) return Bilinen(Tur.Baslatici);
        phoenix = aile == Discord.Yapi.Phoenix;
        if (!Discord.Etkin || !Discord.OtomatikIzleme) return Bilinen(Tur.Istemci);
        // Komut satırı yalnızca doğrulanmış Discord için okunur; ortam değişkenleri hiç okunmaz.
        using var h = Surec.Ac(pid, Surec.SinirliSorgu | Surec.BellekOku);
        if (h == null || Surec.Oku(h, degiskenler: null)?.KomutSatiri is not string komut) return Bilinen(Tur.Istemci);
        if (!komut.Contains("--type=")) return Bilinen(Tur.Ana);
        if (komut.Contains("NetworkService")) return Bilinen(Tur.Ag);
        string tur = komut[(komut.IndexOf("--type=", StringComparison.Ordinal) + 7)..].Split(' ', '"')[0];
        return tur switch
        {
            "renderer" => Bilinen(Tur.Renderer),
            "gpu-process" => Bilinen(Tur.Gpu),
            "utility" => Bilinen(Tur.Utility),
            "crashpad-handler" => Bilinen(Tur.Crashpad),
            _ => (tur, new(Tur.Yardimci, phoenix))
        };
    }
}
