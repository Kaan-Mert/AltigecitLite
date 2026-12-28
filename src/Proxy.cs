// İşin kendisi: yerel proxy, ClientHello bölme, şifreli DNS ve PAC kuralı.

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

static class Proxy
{
    // Sırayla denenir. ClientHello cevaplanmadan tekrar gönderilebildiği için tarayıcı başarısız denemeleri fark etmez.
    enum Yontem
    {
        Kayit,     // iki ayrı TLS kaydı, tek TCP paketi
        Bol,       // iki ayrı TCP paketi
        KayitBol,  // iki TLS kaydı + üç TCP paketi
        Ters,      // ilk parça TTL=1 ile yolda ölür, ikinci parça önce varır; Windows ilkini sonra yeniden yollar
    }

    static string YontemAdi(Yontem y) => !Dil.Ingilizce ? y.ToString() : y switch
    {
        Yontem.Kayit => "record split",
        Yontem.Bol => "packet split",
        Yontem.KayitBol => "record and packet split",
        Yontem.Ters => "reverse order",
        _ => y.ToString()
    };

    static readonly TimeSpan BaglanmaSuresi = TimeSpan.FromSeconds(5);
    static readonly TimeSpan CevapSuresi = TimeSpan.FromSeconds(4);
    static readonly TimeSpan IstekSuresi = TimeSpan.FromSeconds(10); // istek başlığı ve ilk TLS mesajı için, ayrı ayrı
    static readonly TimeSpan YariKapaliSuresi = TimeSpan.FromSeconds(60); // bir yön kapandıktan sonra öbürü bu kadar sessiz kalırsa kapatılır
    const int EnFazlaBaglanti = 512;
    static readonly SemaphoreSlim yer = new(EnFazlaBaglanti);

    // Discord'un ses sunucuları 443 dışında bu portları da kullanıyor (Discord kayıtlarında görüldü).
    static readonly int[] portlar = [443, 2053, 2083, 2087, 2096, 8443];
    static string[] siteler = [];
    static bool yerelTest;
    static readonly ConcurrentDictionary<string, Yontem> calisan = new(); // site başına işe yarayan yöntem
    static volatile Yontem varsayilan = Yontem.Kayit;
    static string agKimligi = "";
    public static bool AyrintiliSonuc; // --penceresiz: her bağlantının sonucunu yaz (testler için)

    public static event Action<string, bool>? Loglandi; // (satır, hata mı)

    public static void Baslat(int port, string[] siteListesi, bool yerelTestModu = false)
    {
        siteler = siteListesi;
        yerelTest = yerelTestModu;
        var dinleyici = new TcpListener(IPAddress.Loopback, port); // sadece bu bilgisayar; ağdaki başkası bağlanamaz
        dinleyici.Start();
        string pac = Pac.Olustur(siteler, port);

        // Başka bir ağa geçilince (ev internetinden telefona) o ağda işe yarayan yöntem farklı olabilir: yöntemleri baştan dene,
        // DNS kayıtlarını yenile. Yalnızca ağ geçidi değişince; IPv6 adresinin kendiliğinden yenilenmesi sayılmaz.
        agKimligi = AgKimligi();
        NetworkChange.NetworkAddressChanged += (_, _) =>
        {
            string yeni = AgKimligi();
            if (yeni == agKimligi) return;
            agKimligi = yeni;
            calisan.Clear();
            varsayilan = Yontem.Kayit;
            Dns.Eskit();
            Istatistik.AgDegisti();
            Log("-", Dil.Sec("ağ değişti: engel aşma yöntemleri ve DNS kayıtları yenilenecek", "network changed, refreshing connection methods and DNS records"), hata: false);
        };
        _ = Task.Run(async () =>
        {
            while (true)
            {
                Socket istemci;
                try { istemci = await dinleyici.AcceptSocketAsync(); }
                catch (SocketException) { continue; } // bağlanan program vazgeçti; dinlemeye devam
                if (!yer.Wait(0))
                {
                    istemci.Dispose();
                    BirKezLogla("-", string.Format(Dil.Sec("aynı anda {0} bağlantı sınırı doldu, fazlası kapatılıyor", "simultaneous connection limit reached ({0}), closing excess connections"), EnFazlaBaglanti));
                    continue;
                }
                _ = Task.Run(async () =>
                {
                    try { await Isle(istemci, pac); }
                    finally { yer.Release(); }
                });
            }
        });
    }

    static async Task Isle(Socket istemci, string pac)
    {
        string host = "?";
        using (istemci)
        try
        {
            istemci.NoDelay = true;
            var yaz = new NetworkStream(istemci);
            var oku = new BufferedStream(yaz, 32 * 1024); // yalnızca okumak için

            using var baslikSuresi = new CancellationTokenSource(IstekSuresi);
            string baslik = await BaslikOku(oku, baslikSuresi.Token);
            string[] istek = baslik.Split("\r\n")[0].Split(' ');
            if (istek is ["GET", "/altigecit-lite.pac", _])
            {
                // PAC'ta site listesi var; web siteleri okuyamasın. Host denetimi: kendi adını 127.0.0.1'e yönlendiren site (DNS rebinding).
                // nosniff ve Cross-Origin-Resource-Policy: PAC'ı <script> olarak sayfasına katan site.
                if (!baslik.Contains("\r\nHost: 127.0.0.1:", StringComparison.OrdinalIgnoreCase))
                {
                    await Yaz(yaz, Yasak);
                    return;
                }
                await Yaz(yaz, "HTTP/1.1 200 OK\r\nContent-Type: application/x-ns-proxy-autoconfig\r\n" +
                               "X-Content-Type-Options: nosniff\r\nCross-Origin-Resource-Policy: same-origin\r\n" +
                               $"Content-Length: {Encoding.ASCII.GetByteCount(pac)}\r\nConnection: close\r\n\r\n{pac}");
                return;
            }
            int ikiNokta;
            if (istek is not ["CONNECT", var hedef, _] || (ikiNokta = hedef.LastIndexOf(':')) < 1
                || !ushort.TryParse(hedef[(ikiNokta + 1)..], out ushort port))
            {
                await Yaz(yaz, "HTTP/1.1 405 Method Not Allowed\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                return;
            }
            host = hedef[..ikiNokta].ToLowerInvariant().TrimEnd('.');

            // Windows'un PAC kuralı sadece tavsiyedir; Altıgeçit Lite'a doğrudan bağlanan program da aynı listeye uymalı.
            string? red = yerelTest ? null : !AdGecerli(host) || !Listede(host) ? Dil.Sec("listede yok, engellendi", "blocked, not on the site list")
                : !portlar.Contains(port) ? string.Format(Dil.Sec("{0} portuna izin yok, engellendi", "blocked, port {0} is not allowed"), port) : null;
            if (red != null)
            {
                BirKezLogla(host, red);
                await Yaz(yaz, Yasak);
                return;
            }

            // Bağlantıyı hangi program açtı: Discord'un güncelleyicisi ana süreçte, ekranı ise ağ sürecinden bağlanır.
            var kaynak = Istatistik.Kaynak(istemci);
            var sayac = Istatistik.Al(host, kaynak);
            Istatistik.Kaydet(sayac, s => s.Baglanti++);
            void Basarisiz(Dil.Metin neden, bool logla = true)
            {
                Istatistik.Kaydet(sayac, s => { s.Basarisiz++; s.SonSorun = neden; });
                if (logla) Log(host, $"{neden} · {kaynak}");
            }

            IPAddress[] ipler;
            Socket sunucu;
            try
            {
                ipler = yerelTest ? [IPAddress.Loopback] : (await Dns.Coz(host)).Where(Genel).ToArray();
                if (ipler.Length == 0)
                {
                    BirKezLogla(host, Dil.Sec("yerel ağ adresine gidiyor, engellendi", "blocked, destination resolves to a local network address"));
                    Basarisiz(new Dil.Metin("yerel ağ adresine gidiyor, engellendi", "blocked, destination resolves to a local network address"), logla: false);
                    await Yaz(yaz, Yasak);
                    return;
                }
                sunucu = await Baglan(ipler, port);
            }
            catch (Exception e)
            {
                Basarisiz(e switch
                {
                    DnsHatasi dns => dns.Aciklama,
                    OperationCanceledException => new($"hedef sunucu {BaglanmaSuresi.Seconds} sn içinde cevap vermedi", $"no response from the destination within {BaglanmaSuresi.Seconds} s"),
                    SocketException se => new($"hedef sunucuya bağlanılamadı ({se.SocketErrorCode})", $"could not reach the destination ({se.SocketErrorCode})"), // yerelleştirilmiş ham metin değil
                    _ => new("hedef sunucuya bağlanılamadı", "could not reach the destination"),
                });
                await Yaz(yaz, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                return;
            }

            try
            {
                await Yaz(yaz, "HTTP/1.1 200 Connection Established\r\n\r\n");

                // İlk TLS kaydını tam olarak al (5 bayt başlık + gövde).
                using var helloSuresi = new CancellationTokenSource(IstekSuresi);
                byte[] hello = new byte[5];
                int kes = 0;
                string? sunucuAdi = null;
                try
                {
                    await oku.ReadExactlyAsync(hello, helloSuresi.Token);
                    if (hello[0] == 0x16)
                    {
                        Array.Resize(ref hello, 5 + BinaryPrimitives.ReadUInt16BigEndian(hello.AsSpan(3)));
                        await oku.ReadExactlyAsync(hello.AsMemory(5), helloSuresi.Token);
                        kes = KesmeNoktasi(hello, out sunucuAdi);
                    }
                }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or EndOfStreamException)
                {
                    Istatistik.Kaydet(sayac, s => s.EksikIlk++); // program ilk TLS mesajını göndermedi ya da bitirmedi
                    if (AyrintiliSonuc) Log(host, "sonuç: EksikIlkMesaj", hata: false);
                    return;
                }
                if (sunucuAdi == null)
                {
                    BirKezLogla(host, Dil.Sec("geçerli TLS sunucu adı yok, engellendi", "blocked, no valid TLS server name"));
                    Basarisiz(new Dil.Metin("geçerli TLS sunucu adı yok, engellendi", "blocked, no valid TLS server name"), logla: false);
                    return;
                }
                if (!string.Equals(host, sunucuAdi.TrimEnd('.'), StringComparison.OrdinalIgnoreCase))
                {
                    BirKezLogla(host, Dil.Sec("TLS sunucu adı istenen hedefle uyuşmuyor, engellendi", "blocked, TLS server name does not match the requested destination"));
                    Basarisiz(new Dil.Metin("TLS sunucu adı istenen hedefle uyuşmuyor, engellendi", "blocked, TLS server name does not match the requested destination"), logla: false);
                    return;
                }

                Yontem ilk = calisan.GetValueOrDefault(host, varsayilan);
                Yontem[] sira = [ilk, .. Enum.GetValues<Yontem>().Where(y => y != ilk)];
                byte[]? cevap = null;
                string? tlsSurumu = null;
                for (int i = 0; i < sira.Length && cevap == null; i++)
                {
                    if (i > 0)
                    {
                        sunucu.Dispose();
                        ipler = [.. ipler[1..], ipler[0]]; // belki sorun o IP'dedir: sıradakini dene
                        try { sunucu = await Baglan(ipler, port); }
                        catch (Exception e) when (e is SocketException or OperationCanceledException) { continue; }
                    }
                    cevap = await Dene(sunucu, hello, kes, sira[i], sonDeneme: i == sira.Length - 1);
                    if (cevap == null || cevap[0] != 0x16) continue;
                    // Sunucu el sıkışmaya başladı. Bağlantı henüz kurulmuş sayılmaz: sonucu aktarım bitince belli olur.
                    bool ilkKez = false;
                    string? tls = tlsSurumu = TlsSurumu(cevap);
                    Istatistik.Kaydet(sayac, s => { ilkKez = ++s.Yanit == 1; if (tls != null) s.Tls = tls; });
                    if (ilkKez || !calisan.TryGetValue(host, out Yontem eski) || eski != sira[i])
                        Log(host, string.Format(Dil.Sec("sunucu yanıt verdi ({0}{1}) · {2}", "server responded ({0}{1}) · {2}"), YontemAdi(sira[i]), (tls != null ? $", TLS {tls}" : ""), kaynak), hata: false);
                    if (calisan.Count > 1000) calisan.Clear();
                    calisan[host] = sira[i];
                    if (i > 0) varsayilan = sira[i]; // bu ağda işe yarayanı diğer sitelerde de önce dene
                }
                if (cevap == null)
                {
                    calisan.TryRemove(host, out _);
                    Basarisiz(new Dil.Metin("sunucuya bağlanıldı ama cevap gelmedi, 4 yöntem de denendi (DPI engeli ya da ağ sorunu)", "connected but received no response after all four methods (possible DPI filtering or network issue)"));
                    return;
                }
                await yaz.WriteAsync(cevap);
                if (cevap[0] != 0x16) // sunucu TLS el sıkışmasını kabul etmedi: hatasını ilettik, veri aktarımı başlamasın
                {
                    Basarisiz(new Dil.Metin("sunucu TLS bağlantısını reddetti", "server rejected the TLS connection"));
                    return;
                }

                // Buradan sonrası şifreli trafik; dokunmadan iki yöne aktar. İki yönün TLS kayıtlarının yalnızca 5 baytlık başlığına
                // bakılır (Aktarim). Sunucunun ilk cevabı da sayılır, kayıt sınırları kaymasın.
                bool? tls13 = tlsSurumu switch { "1.3" => true, null => null, _ => false };
                var aktarim = new Aktarim(tls13)
                {
                    Tamamlaninca = () => Istatistik.Kaydet(sayac, s => s.TlsTamam(tls13)), // açık bağlantı da sayılsın
                };
                aktarim.Sunucu(cevap);
                Istatistik.Kaydet(sayac, s => s.Acik++);
                try
                {
                    var sunucuAkis = new NetworkStream(sunucu);
                    Task<Bitis> gidis = Aktar(oku, sunucuAkis, sunucu, aktarim, sunucudan: false);
                    Task<Bitis> donus = Aktar(sunucuAkis, yaz, istemci, aktarim, sunucudan: true);
                    await Task.WhenAny(gidis, donus);
                    var (sunucuOnce, nasil) = aktarim.Ilk; // hangisinin önce bittiği görevlerin bitiş sırasından değil, buradan
                    long sessizlik = aktarim.SunucuSessizligi;
                    var ikisi = Task.WhenAll(gidis, donus);
                    // Program yalnızca yazma yönünü kapatmış, cevabı bekliyor olabilir: TLS daha tamamlanmadıysa sonucu yazmadan önce
                    // sunucuya kısa bir süre tanı. Sunucu zaten 3 saniyedir susuyorsa program bekleyip vazgeçmiştir.
                    if (!sunucuOnce && nasil == Bitis.Kapandi && sessizlik < 3000)
                        for (int i = 0; i < 30 && !aktarim.Tamamlandi && !ikisi.IsCompleted; i++) await Task.WhenAny(ikisi, Task.Delay(100));
                    Sonuclandir(host, kaynak, sayac, aktarim, sunucuOnce, nasil, sessizlik);
                    // Bir taraf düzgün kapattıysa (FIN) öbürü, veri aktığı sürece devam eder; hiç veri gelmezse kapatılır. Kesildiyse hemen kapat.
                    if (nasil == Bitis.Kapandi)
                        while (!ikisi.IsCompleted && aktarim.Sessizlik < YariKapaliSuresi.TotalMilliseconds) await Task.WhenAny(ikisi, Task.Delay(1000));
                }
                finally { Istatistik.Kaydet(sayac, s => s.Acik--); }
            }
            finally { sunucu.Dispose(); }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException
                                    or OperationCanceledException or TimeoutException) { } // bağlantı koptu: olağan
        catch (Exception e) { Log(host, string.Format(Dil.Sec("beklenmeyen hata: {0}", "unexpected error: {0}"), e)); }
    }

    // PAC'tan gelen her istek bir alan adı taşır. IP ya da bozuk ad, DNS'e ve bağlantıya geçmeden reddedilir.
    public static bool AdGecerli(string host) => host.Length <= 253 && Uri.CheckHostName(host) == UriHostNameType.Dns;

    const string Yasak = "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

    static bool Listede(string host) =>
        siteler.Any(s => s == "*" || host == s || host.EndsWith("." + s, StringComparison.Ordinal));

    // İnternetteki gerçek bir IPv4 adresi mi? Bu bilgisayar, ev ağı, modem ve özel amaçlı adresler değil.
    static bool Genel(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        byte[] b = ip.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 or >= 224
            || b[0] == 100 && b[1] is >= 64 and <= 127
            || b[0] == 169 && b[1] == 254
            || b[0] == 172 && b[1] is >= 16 and <= 31
            || b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] == 0)
            || b[0] == 198 && (b[1] is 18 or 19));
    }

    // ClientHello'yu yolla, ilk cevabı bekle. null = engellendi (RST, sessizlik veya TLS olmayan cevap).
    static async Task<byte[]?> Dene(Socket s, byte[] hello, int kes, Yontem yontem, bool sonDeneme)
    {
        try
        {
            using var sure = new CancellationTokenSource(CevapSuresi);
            await Gonder(s, hello, kes, yontem);
            byte[] tampon = new byte[16 * 1024];
            int n = await s.ReceiveAsync(tampon, sure.Token);
            // 0x16 = sunucunun el sıkışması. Son denemede ne geldiyse ilet ki tarayıcı gerçek hatayı göstersin.
            return n > 0 && (tampon[0] == 0x16 || sonDeneme) ? tampon[..n] : null;
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException) { return null; }
    }

    static async Task Gonder(Socket s, byte[] hello, int kes, Yontem yontem)
    {
        var akis = new NetworkStream(s);
        byte[] a = hello[..kes], b = hello[kes..];
        if (yontem is Yontem.Kayit or Yontem.KayitBol)
        {
            a = KayitYap(hello, hello.AsSpan(5, kes - 5));
            b = KayitYap(hello, hello.AsSpan(kes));
        }
        switch (yontem)
        {
            case Yontem.Kayit:
                await akis.WriteAsync((byte[])[.. a, .. b]);
                break;
            case Yontem.Ters:
                short ttl = s.Ttl;
                s.Ttl = 1;
                await akis.WriteAsync(a);
                s.Ttl = ttl;
                await akis.WriteAsync(b);
                break;
            default:
                if (yontem == Yontem.KayitBol)
                {
                    await akis.WriteAsync(a.AsMemory(0, 1));
                    await Task.Delay(10);
                    a = a[1..];
                }
                await akis.WriteAsync(a);
                await Task.Delay(10); // parçalar yolda birleşmesin
                await akis.WriteAsync(b);
                break;
        }
    }

    // Aynı tür ve sürümle yeni bir TLS kaydı: [tür 1][sürüm 2][uzunluk 2][gövde]
    static byte[] KayitYap(byte[] asil, ReadOnlySpan<byte> govde) =>
        [asil[0], asil[1], asil[2], (byte)(govde.Length >> 8), (byte)govde.Length, .. govde];

    // ClientHello içindeki site adını (SNI) ve kesme konumunu aynı uzantıdan al.
    static int KesmeNoktasi(ReadOnlySpan<byte> k, out string? sunucuAdi)
    {
        sunucuAdi = null;
        try
        {
            if (k.Length < 43 || k[1] != 3 || k[5] != 1) return 0;
            int helloSonu = 9 + ((k[6] << 16) | (k[7] << 8) | k[8]);
            k = k[..Math.Min(k.Length, helloSonu)];
            int i = 43; // kayıt 5 + el sıkışma 4 + sürüm 2 + rastgele 32
            i += 1 + k[i]; // oturum kimliği
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(k[i..]); // şifre takımları
            i += 1 + k[i]; // sıkıştırma
            int uzantiBoyu = BinaryPrimitives.ReadUInt16BigEndian(k[i..]);
            i += 2;
            if (i + uzantiBoyu > helloSonu) return 0;
            k = k[..Math.Min(k.Length, i + uzantiBoyu)];
            while (i + 4 <= k.Length)
            {
                int tur = BinaryPrimitives.ReadUInt16BigEndian(k[i..]);
                int boy = BinaryPrimitives.ReadUInt16BigEndian(k[(i + 2)..]);
                if (boy > k.Length - i - 4) return 0;
                if (tur == 0) // server_name
                {
                    if (boy < 6 || BinaryPrimitives.ReadUInt16BigEndian(k[(i + 4)..]) != boy - 2 || k[i + 6] != 0)
                        return 0;
                    int adBoy = BinaryPrimitives.ReadUInt16BigEndian(k[(i + 7)..]);
                    if (adBoy != boy - 5 || adBoy > 253) return 0;
                    string ad = Encoding.ASCII.GetString(k.Slice(i + 9, adBoy));
                    if (Uri.CheckHostName(ad) != UriHostNameType.Dns) return 0;
                    sunucuAdi = ad;
                    // "cdn.discordapp.com" -> "discordapp" kısmının ortası
                    int son = ad.LastIndexOf('.');
                    if (son <= 0) return i + 9 + adBoy / 2;
                    int bas = ad.LastIndexOf('.', son - 1) + 1;
                    return i + 9 + (bas + son) / 2;
                }
                i += 4 + boy;
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException) { } // bozuk/eksik mesaj
        return 0;
    }

    static async Task<Socket> Baglan(IPAddress[] ipler, int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            using var sure = new CancellationTokenSource(BaglanmaSuresi);
            await s.ConnectAsync(ipler, port, sure.Token);
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    internal enum Bitis { Kapandi, Kesildi, Yazilamadi } // kaynak düzgün kapattı / kaynaktan okunamadı (RST) / hedefe yazılamadı

    // Bir yönü aktarır. Hata fırlatmaz, nasıl bittiğini döndürür.
    static async Task<Bitis> Aktar(Stream kaynak, Stream hedef, Socket hedefSoket, Aktarim a, bool sunucudan)
    {
        byte[] t = ArrayPool<byte>.Shared.Rent(32 * 1024);
        try
        {
            while (true)
            {
                int n;
                try { n = await kaynak.ReadAsync(t); }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { return a.Bitti(sunucudan, Bitis.Kesildi); }
                if (n == 0)
                {
                    a.Bitti(sunucudan, Bitis.Kapandi); // kapanışı karşıya iletmeden önce: karşı taraf da hemen kapatırsa sıra karışmasın
                    try { hedefSoket.Shutdown(SocketShutdown.Send); }
                    catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
                    return Bitis.Kapandi;
                }
                if (sunucudan) a.Sunucu(t.AsSpan(0, n));
                else a.Istemci(t.AsSpan(0, n));
                try { await hedef.WriteAsync(t.AsMemory(0, n)); }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { return a.Bitti(sunucudan, Bitis.Yazilamadi); }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(t); }
    }

    // Bir bağlantının TLS el sıkışmasının nereye kadar geldiği: iki yönün kayıt başlıklarından (5 bayt), içerik okunmadan.
    //
    // Kural (ölçümle belirlendi):
    // - Tür 20 (ChangeCipherSpec) tek başına hiçbir şeyin işareti değil: TLS 1.3 istemcisi onu uyumluluk için de, HelloRetryRequest'ten
    //   sonra ikinci ClientHello'dan önce de gönderiyor.
    // - TLS tamamlandı (gözlem): istemciden şifreli kayıt (23) geçtikten SONRA sunucudan da 23 geçti. Sunucunun kendi el sıkışma
    //   kayıtları istemcininkinden önce geçtiği için sayılmaz. TLS 1.2 olduğu biliniyorsa iki tarafın da ChangeCipherSpec'ten sonra
    //   el sıkışma kaydı (şifreli Finished) göndermesi de yeter. Boyuta bakılmaz: TLS 1.3'te 2 baytlık veri de normal kapanış uyarısı
    //   da (23, 19) görünür. Bu, el sıkışmanın iki tarafta bittiğini gösterir; uygulama verisini ya da güncelleme başarısını değil.
    // - Tür 21 (uyarı) TLS tamamlanmadan görülürse "uyarı gönderdi" sayılır; nedeni (sertifika, sürüm...) buradan bilinemez.
    internal sealed class Aktarim
    {
        sealed class Yon
        {
            public readonly byte[] Baslik = new byte[5];
            public int Dolu, Atla, Kayit, Tur = -1; // Tur: gövdesi beklenen kaydın türü
            public bool Ccs, CcsSonrasiEl;
        }

        readonly Yon istemciYonu = new(), sunucuYonu = new();
        readonly bool? tls13; // sunucunun ServerHello'sundan; null: bilinmiyor
        readonly Lock kilit = new();
        bool istemci23, sunucu23Sonra, tamamlandi, istemciUyari, sunucuUyari;
        long sonSunucu = Environment.TickCount64, sonVeri = Environment.TickCount64;
        int ilk; // önce biten yön ve nasıl bittiği, tek sayıda: 0 sürüyor, 4 biti sunucudan okuyan yön, alt bitler Bitis + 1

        public Aktarim(bool? tls13) => this.tls13 = tls13;

        public bool? Tls13 => tls13;

        public Action? Tamamlaninca; // TLS tamamlandığı anda bir kez

        public bool Tamamlandi { get { lock (kilit) return tamamlandi; } }
        public bool IstemciSifreli { get { lock (kilit) return istemci23; } }
        public bool IstemciUyari { get { lock (kilit) return istemciUyari; } }
        public bool SunucuUyari { get { lock (kilit) return sunucuUyari; } }
        public long SunucuSessizligi => Environment.TickCount64 - Volatile.Read(ref sonSunucu);

        public long Sessizlik => Environment.TickCount64 - Volatile.Read(ref sonVeri); // iki yönde de

        public void Istemci(ReadOnlySpan<byte> v)
        {
            Volatile.Write(ref sonVeri, Environment.TickCount64);
            Isle(istemciYonu, v, sunucudan: false);
        }

        public void Sunucu(ReadOnlySpan<byte> v)
        {
            Volatile.Write(ref sonSunucu, Environment.TickCount64);
            Volatile.Write(ref sonVeri, Environment.TickCount64);
            Isle(sunucuYonu, v, sunucudan: true);
        }

        void Isle(Yon y, ReadOnlySpan<byte> v, bool sunucudan)
        {
            Action? haber = null;
            lock (kilit)
            {
                // Bir kayıt, gövdesinin son baytı geldiğinde sayılır: başlığı gelip gövdesi gelmeden kapanan kayıt görülmüş sayılmaz.
                while (v.Length > 0 && !tamamlandi && y.Kayit < 256)
                {
                    if (y.Atla > 0)
                    {
                        int n = Math.Min(y.Atla, v.Length);
                        y.Atla -= n;
                        v = v[n..];
                        if (y.Atla == 0) haber ??= KayitBitti(y, sunucudan);
                        continue;
                    }
                    int m = Math.Min(5 - y.Dolu, v.Length);
                    v[..m].CopyTo(y.Baslik.AsSpan(y.Dolu));
                    y.Dolu += m;
                    v = v[m..];
                    if (y.Dolu < 5) break;
                    y.Dolu = 0;
                    y.Kayit++;
                    y.Tur = y.Baslik[0];
                    y.Atla = (y.Baslik[3] << 8) | y.Baslik[4];
                    if (y.Atla == 0) haber ??= KayitBitti(y, sunucudan);
                }
            }
            haber?.Invoke();
        }

        // Gövdesi tamamlanan kaydı işler (kilit içinde). TLS bu kayıtla tamamlandıysa haber verilecek eylemi döndürür.
        Action? KayitBitti(Yon y, bool sunucudan)
        {
            switch (y.Tur)
            {
                case 20: y.Ccs = true; break;
                case 22: if (y.Ccs) y.CcsSonrasiEl = true; break;
                case 21: if (sunucudan) sunucuUyari = true; else istemciUyari = true; break;
                case 23: if (!sunucudan) istemci23 = true; else if (istemci23) sunucu23Sonra = true; break;
            }
            y.Tur = -1;
            if (tamamlandi || !(sunucu23Sonra || tls13 == false && istemciYonu.CcsSonrasiEl && sunucuYonu.CcsSonrasiEl)) return null;
            tamamlandi = true;
            return Tamamlaninca;
        }

        // Bir yön bittiği anda çağrılır. Yalnızca ilk çağrı sayılır. Bitiş sırası görevlerin tamamlanma sırasıyla anlaşılmaz:
        // istemci kapatınca Altıgeçit Lite kapanışı sunucuya iletir, sunucu da hemen kapatır ve o görev önce tamamlanabilir.
        public Bitis Bitti(bool sunucudan, Bitis b)
        {
            Interlocked.CompareExchange(ref ilk, (sunucudan ? 4 : 0) | ((int)b + 1), 0);
            return b;
        }

        public (bool Sunucudan, Bitis Nasil) Ilk
        {
            get
            {
                int d = Volatile.Read(ref ilk);
                return ((d & 4) != 0, (Bitis)((d & 3) - 1));
            }
        }
    }

    internal enum Sonuc
    {
        Sorunsuz,          // TLS kayıtları iki yönde görüldü, olağan kapanış
        SonradanKesildi,   // TLS kayıtları iki yönde görüldü, sonra sunucu tarafı kesti (uzun bağlantılarda olağan olabilir)
        ProgramUyari,      // TLS tamamlanmadan program bir TLS uyarısı gönderdi
        SunucuUyari,       // TLS tamamlanmadan sunucu bir TLS uyarısı gönderdi
        SunucuKesti,       // TLS tamamlanmadan sunucu tarafından RST
        SunucuKapatti,     // TLS tamamlanmadan sunucu tarafı kapattı
        DevamiGelmedi,     // sunucunun cevabı yarım kaldı, program bekleyip vazgeçti
        ProgramBirakti,    // program, şifreli kayıt da uyarı da göndermeden kapattı
        Bilinmiyor,        // program şifreli bir kayıt gönderip kapattı: bitiş mi şifreli uyarı mı, dışarıdan anlaşılamaz
        KapanisBelirsiz,   // TLS 1.3 (ya da sürüm bilinmiyor): program şifreli kayıt gönderdi, sunucu kayıt göndermeden düzgün kapattı.
                           // Biletsiz bir sunucunun olağan kapanışı da olabilir, red de: dışarıdan anlaşılamaz
    }

    // Bağlantı bittiğinde ne olduğu. Saf: testler doğrudan çağırır.
    internal static Sonuc Siniflandir(bool tamamlandi, bool istemciUyari, bool sunucuUyari, bool istemciSifreli,
                                      bool sunucuTarafi, bool kesildi, long sunucuSessizligi, bool? tls13)
    {
        if (tamamlandi) return sunucuTarafi && kesildi ? Sonuc.SonradanKesildi : Sonuc.Sorunsuz;
        if (istemciUyari) return Sonuc.ProgramUyari;
        if (sunucuUyari) return Sonuc.SunucuUyari;
        if (sunucuTarafi && !kesildi && istemciSifreli && tls13 != false) return Sonuc.KapanisBelirsiz;
        if (sunucuTarafi) return kesildi ? Sonuc.SunucuKesti : Sonuc.SunucuKapatti;
        if (sunucuSessizligi >= 3000) return Sonuc.DevamiGelmedi;
        return istemciSifreli ? Sonuc.Bilinmiyor : Sonuc.ProgramBirakti;
    }

    internal static string? Aciklama(Sonuc s, bool istemciSifreli, bool? tls13 = null) =>
        AciklamaDili(s, istemciSifreli, tls13, Dil.Ingilizce);

    static string? AciklamaDili(Sonuc s, bool istemciSifreli, bool? tls13, bool ingilizce)
    {
        string Sec(string tr, string en) => ingilizce ? en : tr;
        return s switch
        {
            Sonuc.SonradanKesildi => tls13 == false
                ? Sec("TLS el sıkışma kayıtları iki yönde görüldükten sonra sunucu tarafı bağlantıyı kesti", "server side disconnected after TLS handshake records were seen in both directions")
                : Sec("şifreli kayıtlar iki yönde görüldükten sonra sunucu tarafı bağlantıyı kesti (sunucunun reddi, kopma ya da olağan kapanış olabilir; TLS 1.3'te içerik dışarıdan görülmez)", "server side disconnected after encrypted records in both directions (possible rejection, interruption or normal closure, TLS 1.3 contents are hidden)"),
            Sonuc.KapanisBelirsiz => Sec("program şifreli kayıt gönderdikten sonra sunucu tarafı kayıt göndermeden kapattı (TLS 1.3'te el sıkışmasının kabul edilip edilmediği dışarıdan görülmez)", "server side closed without sending a record after the app sent encrypted data (TLS 1.3 handshake acceptance cannot be verified externally)"),
            Sonuc.ProgramUyari => Sec("program TLS el sıkışması sırasında uyarı gönderip bağlantıyı bitirdi (sertifika ya da TLS uyumu sorunu olabilir)", "app sent a TLS alert during the handshake and disconnected (possible certificate or compatibility issue)"),
            Sonuc.SunucuUyari => Sec("sunucu TLS el sıkışması sırasında uyarı gönderdi (bağlantıyı kabul etmedi)", "server sent a TLS alert during the handshake and rejected the connection"),
            // TLS 1.3'te (ya da sürüm bilinmezken) program şifreli kayıt gönderdiyse el sıkışmasının nerede kaldığı dışarıdan görülmez:
            // sunucunun reddi de şifreli gider ve RST gelince Windows okunmamış veriyi atabilir.
            Sonuc.SunucuKesti or Sonuc.SunucuKapatti when istemciSifreli && tls13 != false =>
                string.Format(Sec("program şifreli kayıt gönderdikten sonra sunucu tarafı bağlantıyı {0} ", "server side {0} the connection after the app sent encrypted data "), (s == Sonuc.SunucuKesti ? Sec("kesti", "dropped") : Sec("kapattı", "closed"))) +
                Sec("(TLS 1.3'te el sıkışmasının kabul edilip edilmediği dışarıdan görülmez; sunucu reddetmiş de olabilir)", "(TLS 1.3 handshake acceptance cannot be verified externally, rejection is possible)"),
            Sonuc.SunucuKesti or Sonuc.SunucuKapatti =>
                string.Format(Sec("TLS el sıkışması bitmeden sunucu tarafı bağlantıyı {0} ", "server side {0} the connection before the TLS handshake finished "), (s == Sonuc.SunucuKesti ? Sec("kesti", "dropped") : Sec("kapattı", "closed"))) +
                (istemciSifreli ? Sec("(neden kesin değil: program şifreli bir kayıt göndermişti)", "(cause uncertain, the app sent an encrypted record)") : Sec("(DPI ya da ağ sorunu olabilir)", "(possible DPI filtering or network issue)")),
            Sonuc.DevamiGelmedi => Sec("sunucunun cevabının devamı gelmedi, program bekleyip vazgeçti (DPI ya da ağ sorunu olabilir)", "server response stalled and the app stopped waiting (possible DPI filtering or network issue)"),
            Sonuc.ProgramBirakti => Sec("program TLS el sıkışmasını uyarı göndermeden bıraktı (nedeni bilinmiyor)", "app ended the TLS handshake without an alert (cause unknown)"),
            _ => null,
        };
    }

    // Bağlantı bitti: sonucu bir kez say, sorunluysa yaz. Gözlenen kapanış yönü ile neden ayrı: uyarı görüldüyse neden odur.
    static void Sonuclandir(string host, Istatistik.KaynakBilgisi kaynak, Istatistik.Sayaclar sayac, Aktarim a, bool sunucuOnce, Bitis ilk, long sessizlik)
    {
        bool sunucu = sunucuOnce ? ilk != Bitis.Yazilamadi : ilk == Bitis.Yazilamadi; // bağlantıyı sunucu tarafı mı bitirdi
        bool kesildi = sunucuOnce ? ilk == Bitis.Kesildi : ilk == Bitis.Yazilamadi;
        bool tamam = a.Tamamlandi, sifreli = a.IstemciSifreli;
        var sonuc = Siniflandir(tamam, a.IstemciUyari, a.SunucuUyari, sifreli, sunucu, kesildi, sessizlik, a.Tls13);
        Dil.Metin? sorun = AciklamaDili(sonuc, sifreli, a.Tls13, false) is string tr
            ? new(tr, AciklamaDili(sonuc, sifreli, a.Tls13, true)!) : null;
        Istatistik.Kaydet(sayac, s =>
        {
            switch (sonuc)
            {
                case Sonuc.Sorunsuz: break;
                case Sonuc.SonradanKesildi: s.SonradanKesildi++; break;
                case Sonuc.Bilinmiyor or Sonuc.KapanisBelirsiz: s.Bilinmiyor++; break;
                case Sonuc.ProgramUyari or Sonuc.ProgramBirakti: s.Birakildi++; break;
                default: s.ErkenKesildi++; break;
            }
            if (sorun != null) s.SonSorun = sorun;
        });
        if (AyrintiliSonuc) Log(host, $"sonuç: {sonuc}", hata: false); // yalnızca --penceresiz (testler)
        // Kayıtlar iki yönde görüldükten sonraki kesilme uzun açık kalan bağlantılarda, belirsiz kapanış biletsiz sunucularda olağan
        // olabilir: Hatalar'a değil, Tümü'ne yazılır.
        if (sorun != null) SinirliLogla(host, $"{sorun} · {kaynak}", hata: sonuc is not (Sonuc.SonradanKesildi or Sonuc.KapanisBelirsiz));
    }

    // Sunucunun seçtiği TLS sürümü (ServerHello'dan). Bulunamazsa null.
    public static string? TlsSurumu(ReadOnlySpan<byte> k)
    {
        try
        {
            if (k.Length < 44 || k[0] != 0x16 || k[5] != 2) return null; // el sıkışma kaydı, ServerHello
            int boy = 9 + ((k[6] << 16) | (k[7] << 8) | k[8]);
            if (boy > k.Length) return null; // yarım geldi: sürüm uzantısı eksik olabilir, tahmin etme
            k = k[..boy];
            int surum = (k[9] << 8) | k[10];
            int i = 43; // kayıt 5 + el sıkışma 4 + sürüm 2 + rastgele 32
            i += 1 + k[i]; // oturum kimliği
            i += 3; // şifre takımı, sıkıştırma
            if (i + 2 <= k.Length)
            {
                int son = Math.Min(k.Length, i + 2 + ((k[i] << 8) | k[i + 1]));
                for (i += 2; i + 4 <= son; i += 4 + ((k[i + 2] << 8) | k[i + 3]))
                    if (((k[i] << 8) | k[i + 1]) == 43 && i + 6 <= son) // supported_versions: TLS 1.3 burada yazar
                    {
                        surum = (k[i + 4] << 8) | k[i + 5];
                        break;
                    }
            }
            return surum switch { 0x0304 => "1.3", 0x0303 => "1.2", 0x0302 => "1.1", 0x0301 => "1.0", _ => null };
        }
        catch (IndexOutOfRangeException) { return null; }
    }

    // Aynı satır dakikada en fazla bir kez: Discord aynı adrese art arda bağlanınca liste dolmasın.
    static readonly ConcurrentDictionary<string, long> sonLog = new();
    public static void SinirliLogla(string host, string mesaj, bool hata)
    {
        long simdi = Environment.TickCount64;
        if (sonLog.TryGetValue(host + mesaj, out long once) && simdi - once < 60_000) return;
        if (sonLog.Count > 500) sonLog.Clear();
        sonLog[host + mesaj] = simdi;
        Log(host, mesaj, hata);
    }

    static string AgKimligi()
    {
        try
        {
            return string.Join(",", NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses.Select(g => g.Address.ToString()))
                .Order());
        }
        catch (NetworkInformationException) { return ""; }
    }

    static async Task<string> BaslikOku(Stream s, CancellationToken iptal)
    {
        var sb = new StringBuilder();
        byte[] bir = new byte[1];
        while (sb.Length < 16 * 1024)
        {
            await s.ReadExactlyAsync(bir, iptal);
            sb.Append((char)bir[0]);
            if (bir[0] == '\n' && sb.Length >= 4 && sb.ToString(sb.Length - 4, 4) == "\r\n\r\n") return sb.ToString();
        }
        throw new IOException(Dil.Sec("istek başlığı çok uzun", "request header too long"));
    }

    static ValueTask Yaz(Stream s, string metin) => s.WriteAsync(Encoding.ASCII.GetBytes(metin));

    // Engellenen istek tekrar tekrar gelebilir; listeyi doldurmasın.
    // Tekrarları yalnız son 200 farklı uyarı içinde bastır. Eski anahtarlar
    // bellekte birikip yeni bildirimleri oturumun sonuna dek susturmasın.
    static readonly HashSet<(string, string)> loglanan = [];
    static readonly Queue<(string, string)> logSirasi = new();
    internal static void BirKezLogla(string host, string mesaj)
    {
        lock (loglanan)
        {
            if (!loglanan.Add((host, mesaj))) return;
            logSirasi.Enqueue((host, mesaj));
            if (logSirasi.Count > 200) loglanan.Remove(logSirasi.Dequeue());
        }
        Log(host, mesaj);
    }

    public static void Log(string host, string mesaj, bool hata = true) => Loglandi?.Invoke($"{DateTime.Now:HH:mm:ss}  {host}  {mesaj}", hata);
}

sealed class DnsHatasi(Dil.Metin neden) : Exception(neden.ToString())
{
    public Dil.Metin Aciklama => neden;
}

// Şifreli DNS (DoH). Sunuculara IP ile gidilir, sertifikaları .NET doğrular; arada değiştirilemez.
// Bilerek sistem DNS'ine dönülmez: engelli siteler için sahte adres verebiliyor.
static class Dns
{
    public static readonly string[] Adlar = ["1.1.1.1", "8.8.8.8"];
    static readonly string[] sunucular =
        ["https://1.1.1.1/dns-query?type=A&name=", "https://8.8.8.8/resolve?type=A&name="];
    static readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(4) };
    static readonly ConcurrentDictionary<string, (IPAddress[] Ipler, DateTime Bitis)> onbellek = new();
    static readonly ConcurrentDictionary<(string Host, int Nesil), Lazy<Task<IPAddress[]>>> suruyor = new();
    sealed record SonDurum(DateTime Zaman, Cevap Cevap, Dil.Metin Ayrinti); // tek başvuruyla yazılır: rapor yarım değer okumaz
    static readonly SonDurum?[] durum = new SonDurum?[2];
    static int nesil; // ağ değişince artar: değişimden önce başlamış sorgu yeni önbelleğe ve durum satırına yazmaz

    // Testler değiştirir.
    public static Func<string, Task<string>> Getir = adres => http.GetStringAsync(adres);
    public static TimeSpan EskiSinir = TimeSpan.FromHours(24); // DNS'e ulaşılamazsa süresi geçmiş adres en fazla bu kadar kullanılır
    public const int EnFazlaKayit = 1000;

    // Bir DNS sunucusunun cevabı. "Ulaşıldı" ile "ad çözüldü" ayrı: SERVFAIL dönen sunucu çalışıyor sayılmaz.
    public enum Cevap { Adres, AdYok, SunucuHatasi, BosCevap, Bozuk, Ulasilamadi }

    static Dns() => http.DefaultRequestHeaders.Add("Accept", "application/dns-json");

    public static async Task<IPAddress[]> Coz(string host)
    {
        if (IPAddress.TryParse(host, out var ip)) return [ip];
        if (onbellek.TryGetValue(host, out var kayit) && kayit.Bitis > DateTime.UtcNow) return kayit.Ipler;
        // Aynı ad için aynı ağda süren bir sorgu varsa onun sonucunu bekle: Discord açılırken aynı sunucuya aynı anda çok bağlantı açar.
        int n = Volatile.Read(ref nesil);
        var sorgu = suruyor.GetOrAdd((host, n), a => new Lazy<Task<IPAddress[]>>(() => Sorgula(a.Host, a.Nesil)));
        try { return await sorgu.Value; }
        finally { suruyor.TryRemove(new KeyValuePair<(string, int), Lazy<Task<IPAddress[]>>>((host, n), sorgu)); }
    }

    // JSON DNS cevabını yorumlar (Google ve Cloudflare biçimi). Saf: testler doğrudan çağırır.
    public static (Cevap Cevap, IPAddress[] Ipler, int Ttl) Yorumla(string metin)
    {
        try
        {
            using var json = JsonDocument.Parse(metin);
            int durumKodu = json.RootElement.TryGetProperty("Status", out var s) ? s.GetInt32() : 0;
            if (durumKodu == 3) return (Cevap.AdYok, [], 0);
            if (durumKodu != 0) return (Cevap.SunucuHatasi, [], 0);
            if (!json.RootElement.TryGetProperty("Answer", out var cevaplar)) return (Cevap.BosCevap, [], 0);
            var a = cevaplar.EnumerateArray().Where(c => c.GetProperty("type").GetInt32() == 1).ToArray();
            if (a.Length == 0) return (Cevap.BosCevap, [], 0);
            var ipler = a.Select(c => IPAddress.Parse(c.GetProperty("data").GetString()!)).ToArray();
            return (Cevap.Adres, ipler, Math.Clamp(a.Min(c => c.GetProperty("TTL").GetInt32()), 60, 3600));
        }
        catch (Exception e) when (e is JsonException or FormatException or KeyNotFoundException or InvalidOperationException
                                    or ArgumentNullException) { return (Cevap.Bozuk, [], 0); }
    }

    // Ulaşılamama nedeni: işletim sisteminin yerelleştirilmiş metni yerine sınıflandırma (paylaşılan özette ham metin olmasın).
    static Dil.Metin Neden(Exception e) => e switch
    {
        TaskCanceledException => new Dil.Metin("4 sn içinde cevap vermedi", "no response within 4 s"),
        HttpRequestException h => h.HttpRequestError switch
        {
            HttpRequestError.ConnectionError => new Dil.Metin("bağlantı kurulamadı", "connection failed"),
            HttpRequestError.SecureConnectionError => new Dil.Metin("TLS bağlantısı kurulamadı", "TLS connection failed"),
            HttpRequestError.InvalidResponse or HttpRequestError.ResponseEnded => new Dil.Metin("cevap yarım ya da geçersiz", "incomplete or invalid response"),
            _ => h.StatusCode is { } k ? new Dil.Metin($"HTTP {(int)k}", $"HTTP {(int)k}") : new Dil.Metin("HTTP hatası", "HTTP error"),
        },
        _ => new Dil.Metin("bilinmeyen hata", "unknown error"),
    };

    static async Task<IPAddress[]> Sorgula(string host, int n)
    {
        onbellek.TryGetValue(host, out var kayit);
        var sonuclar = new List<Cevap>();
        for (int i = 0; i < sunucular.Length; i++)
        {
            string metin;
            try { metin = await Getir(sunucular[i] + Uri.EscapeDataString(host)); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                Durum(i, n, Cevap.Ulasilamadi, Neden(e));
                sonuclar.Add(Cevap.Ulasilamadi);
                continue;
            }
            var (cevap, ipler, ttl) = Yorumla(metin);
            Durum(i, n, cevap, default);
            sonuclar.Add(cevap);
            if (cevap != Cevap.Adres) continue;
            if (n == Volatile.Read(ref nesil)) // ağ bu arada değiştiyse eski ağın cevabını yeni önbelleğe yazma
            {
                if (onbellek.Count >= EnFazlaKayit && !onbellek.ContainsKey(host)) Temizle();
                onbellek[host] = (ipler, DateTime.UtcNow.AddSeconds(ttl));
            }
            return ipler;
        }

        // Hiçbir sunucuya ulaşılamıyor: süresi geçmiş ama bilinen adresi dene. Çok eskiyse kullanma.
        if (sonuclar.All(c => c == Cevap.Ulasilamadi) && kayit.Ipler != null && DateTime.UtcNow - kayit.Bitis < EskiSinir)
        {
            TimeSpan gecen = DateTime.UtcNow - kayit.Bitis;
            Proxy.SinirliLogla(host, Dil.Sec("DNS'e ulaşılamadı, süresi ", "DNS unreachable, using an address that expired ") + (gecen.TotalMinutes < 1 ? Dil.Sec("az önce", "just now") : gecen.TotalHours < 1
                ? string.Format(Dil.Sec("{0:0} dk önce", "{0:0} min ago"), gecen.TotalMinutes) : string.Format(Dil.Sec("{0:0} saat önce", "{0:0} h ago"), gecen.TotalHours)) + Dil.Sec(" dolmuş adres kullanılıyor", ""), hata: true);
            return kayit.Ipler;
        }
        Dil.Metin neden = sonuclar.All(c => c == Cevap.Ulasilamadi) ? new Dil.Metin("1.1.1.1 ve 8.8.8.8 cevap vermedi, internet bağlantını kontrol et", "1.1.1.1 and 8.8.8.8 did not respond. Check your connection")
            : sonuclar.Contains(Cevap.AdYok) ? new Dil.Metin("bu ad yok (NXDOMAIN)", "name does not exist (NXDOMAIN)")
            : sonuclar.Contains(Cevap.SunucuHatasi) ? new Dil.Metin("DNS sunucuları bu adı çözemedi (SERVFAIL)", "DNS servers could not resolve the name (SERVFAIL)")
            : sonuclar.Contains(Cevap.BosCevap) ? new Dil.Metin("bu adın IPv4 adresi yok", "no IPv4 address for this name")
            : new Dil.Metin("DNS cevabı bozuk", "malformed DNS response");
        throw new DnsHatasi(new("DNS çözümlemesi başarısız: " + neden.Tr, "DNS lookup failed: " + neden.En));
    }

    static void Durum(int i, int n, Cevap cevap, Dil.Metin ayrinti)
    {
        if (n == Volatile.Read(ref nesil)) Volatile.Write(ref durum[i], new(DateTime.Now, cevap, ayrinti));
    }

    // Sınır dolunca önce artık kullanılamayacak kadar eskileri, yetmezse hepsini sil.
    static void Temizle()
    {
        foreach (var k in onbellek)
            if (DateTime.UtcNow - k.Value.Bitis > EskiSinir) onbellek.TryRemove(k);
        if (onbellek.Count >= EnFazlaKayit) onbellek.Clear();
    }

    public static int KayitSayisi => onbellek.Count;

    // Ağ değişti: yeni bir nesil başlar (süren sorgulara yeni istek katılmaz, onların cevabı önbelleğe yazılmaz) ve kayıtlar bir
    // sonraki bağlantıda yenilenir. DNS'e ulaşılamazsa eski kayıtlar yine kullanılabilir.
    public static void Eskit()
    {
        Interlocked.Increment(ref nesil);
        foreach (var k in onbellek)
            if (k.Value.Bitis > DateTime.UtcNow) onbellek.TryUpdate(k.Key, (k.Value.Ipler, DateTime.UtcNow), k.Value);
    }

    static string Yaz(Cevap c, Dil.Metin ayrinti) => c switch
    {
        Cevap.Adres => Dil.Sec("çalışıyor", "running"),
        Cevap.AdYok => Dil.Sec("ulaşıldı, ad bulunamadı (NXDOMAIN)", "reachable, name not found (NXDOMAIN)"),
        Cevap.SunucuHatasi => Dil.Sec("ulaşıldı ama adı çözemedi (SERVFAIL)", "reachable, lookup failed (SERVFAIL)"),
        Cevap.BosCevap => Dil.Sec("ulaşıldı, IPv4 adresi dönmedi", "reachable, no IPv4 address returned"),
        Cevap.Bozuk => Dil.Sec("ulaşıldı, cevap bozuk", "reachable, malformed response"),
        _ => string.Format(Dil.Sec("ULAŞILAMADI ({0})", "UNREACHABLE ({0})"), ayrinti),
    };

    public static IEnumerable<string> Durumlar() => Adlar.Select((ad, i) => Volatile.Read(ref durum[i]) is not { } d ? string.Format(Dil.Sec("{0}: henüz sorgu yok", "{0}: no queries yet"), ad)
        : string.Format(Dil.Sec("{0}: {1}, son sorgu {2:HH:mm:ss}", "{0}: {1}, last query {2:HH:mm:ss}"), ad, Yaz(d.Cevap, d.Ayrinti), d.Zaman));

    // Tanılama sekmesindeki "Yenile": iki sunucuyu da ayrı ayrı dene; discord.com için IPv4 adresi dönmeli.
    public static async Task<string[]> Dene() => await Task.WhenAll(Adlar.Select(async (ad, i) =>
    {
        var sure = Stopwatch.StartNew();
        int n = Volatile.Read(ref nesil);
        try
        {
            var (cevap, _, _) = Yorumla(await Getir(sunucular[i] + "discord.com"));
            Durum(i, n, cevap, default);
            return $"{ad}: {Yaz(cevap, default)} ({sure.ElapsedMilliseconds} ms)";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Durum(i, n, Cevap.Ulasilamadi, Neden(e));
            return $"{ad}: {Yaz(Cevap.Ulasilamadi, Neden(e))}";
        }
    }));
}

static class Pac
{
    // Tarayıcıya "hangi site Altıgeçit Lite'tan geçsin" kuralı. Altıgeçit Lite kapalıysa DIRECT ile normal bağlanır.
    public static string Olustur(string[] siteler, int port) => $$"""
        function FindProxyForURL(url, host) {
          if (url.substring(0, 5) == "http:" || isPlainHostName(host) || dnsDomainIs(host, ".local") || /^[0-9.]+$/.test(host) || host.indexOf(":") >= 0) return "DIRECT";
          var s = {{JsonSerializer.Serialize(siteler)}};
          for (var i = 0; i < s.length; i++)
            if (s[i] == "*" || host == s[i] || dnsDomainIs(host, "." + s[i])) return "PROXY 127.0.0.1:{{port}}; DIRECT";
          return "DIRECT";
        }
        """;
}
