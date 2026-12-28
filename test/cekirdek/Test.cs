// DNS, TLS okuma, Discord'un proxy seçimi ve kurulum dosya işleri. Çalıştırma: dotnet run --project test/cekirdek

using System.Diagnostics;
using System.Net;

static class Test
{
    static int kalan;

    static void Kontrol(string ad, bool sonuc, string ek = "")
    {
        if (!sonuc) kalan++;
        Console.WriteLine($"{(sonuc ? "GEÇTİ " : "KALDI ")} {ad}\t{ek}");
    }

    static string DnsCevabi(string ip) => $$"""{"Status":0,"Answer":[{"name":"x","type":1,"TTL":300,"data":"{{ip}}"}]}""";

    static async Task<int> Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        // --- DNS
        int sorgu = 0;
        Dns.Getir = async adres => { Interlocked.Increment(ref sorgu); await Task.Delay(300); return DnsCevabi("203.0.113.7"); };
        var sonuclar = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Dns.Coz("ayni.test")));
        Kontrol("aynı ada eş zamanlı 20 bağlantı tek DNS sorgusu yapıyor", sorgu == 1 && sonuclar.All(s => s.Single().ToString() == "203.0.113.7"), $"({sorgu} sorgu)");
        await Dns.Coz("ayni.test");
        Kontrol("önbellekteki ad yeniden sorulmuyor", sorgu == 1, $"({sorgu} sorgu)");

        Dns.Eskit(); // ağ değişti: kayıt eskidi
        Dns.Getir = _ => throw new HttpRequestException("ağ yok");
        IPAddress[]? eski = null;
        try { eski = await Dns.Coz("ayni.test"); } catch (DnsHatasi) { }
        Kontrol("DNS'e ulaşılamazken yakın zamanda süresi dolmuş adres kullanılıyor", eski?.Single().ToString() == "203.0.113.7");
        Dns.EskiSinir = TimeSpan.Zero;
        bool reddetti = false;
        try { await Dns.Coz("ayni.test"); } catch (DnsHatasi) { reddetti = true; }
        Kontrol("sınırdan eski adres kullanılmıyor", reddetti);
        Dns.EskiSinir = TimeSpan.FromHours(24);

        Dns.Getir = adres => Task.FromResult(DnsCevabi("203.0.113.8"));
        for (int i = 0; i < Dns.EnFazlaKayit + 200; i++) await Dns.Coz($"ad{i}.test");
        Kontrol("DNS önbelleği sınırı aşmıyor", Dns.KayitSayisi <= Dns.EnFazlaKayit, $"({Dns.KayitSayisi} kayıt)");

        int bozuk = 0;
        Dns.Getir = adres => { bozuk++; return Task.FromResult(bozuk == 1 ? """{"Answer":[{"type":1}]}""" : DnsCevabi("203.0.113.9")); };
        IPAddress[]? ikinci = null;
        try { ikinci = await Dns.Coz("bozuk.test"); } catch (Exception e) { Console.WriteLine("    " + e); }
        Kontrol("bozuk DNS cevabı çökertmiyor, ikinci sunucu deneniyor", ikinci?.Single().ToString() == "203.0.113.9");

        // DNS durum kodları (1.5.1): SERVFAIL dönen sunucu "çalışıyor" görünüyordu, hata da "adres bulunamadı" diyordu.
        Kontrol("DNS: A kaydı adres", Dns.Yorumla(DnsCevabi("192.0.2.1")).Cevap == Dns.Cevap.Adres);
        Kontrol("DNS: Status 3 ad yok", Dns.Yorumla("""{"Status":3}""").Cevap == Dns.Cevap.AdYok);
        Kontrol("DNS: Status 2 sunucu hatası", Dns.Yorumla("""{"Status":2}""").Cevap == Dns.Cevap.SunucuHatasi);
        Kontrol("DNS: cevap listesi yok ya da yalnız CNAME: boş", Dns.Yorumla("""{"Status":0}""").Cevap == Dns.Cevap.BosCevap
            && Dns.Yorumla("""{"Status":0,"Answer":[{"type":5,"TTL":60,"data":"x.test."}]}""").Cevap == Dns.Cevap.BosCevap);
        Kontrol("DNS: bozuk veri", Dns.Yorumla("bozuk").Cevap == Dns.Cevap.Bozuk && Dns.Yorumla("""{"Answer":[{"type":1}]}""").Cevap == Dns.Cevap.Bozuk);
        Dns.Getir = _ => Task.FromResult("""{"Status":2}""");
        string? servfail = null;
        try { await Dns.Coz("servfail.test"); } catch (DnsHatasi e) { servfail = e.Message; }
        Kontrol("DNS: iki sunucu da SERVFAIL: 'çalışıyor' denmiyor, hata nedeni doğru",
            servfail?.Contains("SERVFAIL") == true && Dns.Durumlar().All(d => !d.Contains("çalışıyor") && d.Contains("SERVFAIL"))
            && (await Dns.Dene()).All(d => !d.Contains("çalışıyor")), servfail + " | " + string.Join(" | ", Dns.Durumlar()));
        Dns.Getir = _ => Task.FromResult("""{"Status":3}""");
        string? nx = null;
        try { await Dns.Coz("yok.test"); } catch (DnsHatasi e) { nx = e.Message; }
        Kontrol("DNS: NXDOMAIN ayrı söyleniyor", nx?.Contains("NXDOMAIN") == true, nx ?? "");
        Dns.Getir = _ => throw new TaskCanceledException();
        Kontrol("DNS: zaman aşımı ulaşılamadı sayılıyor", (await Dns.Dene()).All(d => d.Contains("ULAŞILAMADI") && d.Contains("4 sn")));

        // Ağ değişimi (1.5.1): değişimden önce başlamış sorgunun geç gelen cevabı yeni önbelleğe yazılmıyor, yeni istek ona katılmıyor.
        int agSorgu = 0; var kapi = new TaskCompletionSource();
        Dns.Getir = async _ => { int no = Interlocked.Increment(ref agSorgu); if (no == 1) await kapi.Task; return DnsCevabi(no == 1 ? "198.51.100.1" : "198.51.100.2"); };
        var eskiAg = Dns.Coz("ag.test"); await Task.Delay(100);
        Dns.Eskit();
        var yeniAg = await Dns.Coz("ag.test");
        kapi.SetResult(); var eskiCevap = await eskiAg;
        var sonra = await Dns.Coz("ag.test");
        Kontrol("DNS: ağ değişiminden sonraki sorgu eski sorguya katılmıyor, eski cevap yeni önbelleğe yazılmıyor",
            eskiCevap[0].ToString() == "198.51.100.1" && yeniAg[0].ToString() == "198.51.100.2" && sonra[0].ToString() == "198.51.100.2" && agSorgu == 2,
            $"(eski {eskiCevap[0]}, yeni {yeniAg[0]}, sonra {sonra[0]}, {agSorgu} sorgu)");
        int ayni = 0;
        Dns.Getir = async _ => { Interlocked.Increment(ref ayni); await Task.Delay(200); return DnsCevabi("198.51.100.3"); };
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Dns.Coz("ayni-ag.test")));
        Kontrol("DNS: ağ değişiminden sonra da aynı ağdaki 20 istek tek sorgu", ayni == 1, $"({ayni} sorgu)");

        // --- TLS
        byte[] ServerHello(int surum, bool destekliSurumler)
        {
            var uzanti = destekliSurumler ? new byte[] { 0, 43, 0, 2, (byte)(surum >> 8), (byte)surum } : [];
            var govde = new List<byte> { 3, 3 };
            govde.AddRange(new byte[32]); // rastgele
            govde.Add(32); govde.AddRange(new byte[32]); // oturum kimliği
            govde.AddRange(new byte[] { 0x13, 0x01, 0 }); // şifre takımı, sıkıştırma
            govde.AddRange(new byte[] { 0, (byte)uzanti.Length }); govde.AddRange(uzanti);
            var el = new List<byte> { 2, 0, (byte)(govde.Count >> 8), (byte)govde.Count }; el.AddRange(govde);
            var kayit = new List<byte> { 22, 3, 3, (byte)(el.Count >> 8), (byte)el.Count }; kayit.AddRange(el);
            return kayit.ToArray();
        }
        Kontrol("ServerHello'dan TLS 1.3 okunuyor", Proxy.TlsSurumu(ServerHello(0x0304, true)) == "1.3");
        Kontrol("ServerHello'dan TLS 1.2 okunuyor", Proxy.TlsSurumu(ServerHello(0x0303, false)) == "1.2");
        Kontrol("yarım ServerHello çökertmiyor", Proxy.TlsSurumu(ServerHello(0x0304, true)[..50]) == null && Proxy.TlsSurumu([22, 3, 3]) == null);

        // TLS gözlemi (1.5.1). Adımlar sırayla: 'i' istemciden, 's' sunucudan geçen kayıtlar. Boyutlar OpenSSL
        // ölçümlerinden: 2 baytlık veri de close_notify da (23, 19).
        byte[] Kayit(byte tur, int boy) => [tur, 3, 3, (byte)(boy >> 8), (byte)boy, .. new byte[boy]];
        Proxy.Aktarim Akis(bool? tls13, params (char Yon, byte[] Bayt)[] adimlar)
        {
            var a = new Proxy.Aktarim(tls13);
            foreach (var (yon, bayt) in adimlar) { if (yon == 'i') a.Istemci(bayt); else a.Sunucu(bayt); }
            return a;
        }
        (char, byte[]) I(params byte[][] k) => ('i', k.SelectMany(x => x).ToArray());
        (char, byte[]) S(params byte[][] k) => ('s', k.SelectMany(x => x).ToArray());
        var sunucuUcusu13 = S(Kayit(22, 122), Kayit(20, 1), Kayit(23, 23), Kayit(23, 814), Kayit(23, 281), Kayit(23, 69));
        Kontrol("TLS: 1.3 normal el sıkışma ve bilet: tamamlandı", Akis(true, sunucuUcusu13, I(Kayit(20, 1), Kayit(23, 69)), S(Kayit(23, 250))).Tamamlandi);
        Kontrol("TLS: 1.3 sunucunun kendi şifreli kayıtları tek başına tamamlanma sayılmıyor",
            !Akis(true, sunucuUcusu13).Tamamlandi && !Akis(true, sunucuUcusu13, I(Kayit(20, 1))).Tamamlandi);
        Kontrol("TLS: ChangeCipherSpec tek başına tamamlanma sayılmıyor", !Akis(null, I(Kayit(20, 1)), S(Kayit(23, 19))).Tamamlandi);
        var hrr = Akis(true, S(Kayit(22, 88)), I(Kayit(20, 1), Kayit(22, 512)), S(Kayit(22, 122), Kayit(20, 1), Kayit(23, 900)), I(Kayit(21, 2)));
        Kontrol("TLS: HelloRetryRequest sonrası red tamamlanma değil, program uyarısı", !hrr.Tamamlandi && hrr.IstemciUyari);
        var sifreliUyari = Akis(true, sunucuUcusu13, I(Kayit(23, 19)));
        Kontrol("TLS: 1.3 istemciden tek şifreli kayıt (bitiş ya da şifreli uyarı) tek başına tamamlanma değil",
            !sifreliUyari.Tamamlandi && sifreliUyari.IstemciSifreli);
        Kontrol("TLS: 1.3 veri yokken iki yönde close_notify tamamlanma sayılıyor (yalnızca el sıkışma gözlemi)",
            Akis(true, sunucuUcusu13, I(Kayit(20, 1), Kayit(23, 69)), I(Kayit(23, 19)), S(Kayit(23, 19))).Tamamlandi);
        Kontrol("TLS: 1.2 veri olmadan tam el sıkışma tamamlanma sayılıyor",
            Akis(false, S(Kayit(22, 90), Kayit(22, 900), Kayit(22, 300), Kayit(22, 4)), I(Kayit(22, 70), Kayit(20, 1), Kayit(22, 40)), S(Kayit(20, 1), Kayit(22, 40))).Tamamlandi);
        Kontrol("TLS: sürüm bilinmiyorsa ChangeCipherSpec + el sıkışma kuralı uygulanmıyor (HRR yanılgısı)",
            !Akis(null, I(Kayit(20, 1), Kayit(22, 512)), S(Kayit(20, 1), Kayit(22, 90))).Tamamlandi);
        var r12 = Akis(false, S(Kayit(22, 90), Kayit(22, 900), Kayit(22, 4)), I(Kayit(21, 2)));
        Kontrol("TLS: 1.2 sertifika reddi program uyarısı", !r12.Tamamlandi && r12.IstemciUyari);
        byte[] karisik = [.. Kayit(23, 3000), .. Kayit(23, 10)];
        var parca = new Proxy.Aktarim(true); // başlığın ortasından, gövdenin ortasından ve ikinci başlığın ilk baytından bölünmüş
        parca.Istemci(karisik[..3]); parca.Istemci(karisik[3..2004]); parca.Istemci(karisik[2004..3006]); parca.Istemci(karisik[3006..]);
        bool oncesi = parca.Tamamlandi;
        parca.Sunucu(Kayit(23, 1));
        Kontrol("TLS: parça parça gelen kayıtlar doğru izleniyor", !oncesi && parca.Tamamlandi && parca.IstemciSifreli);
        Kontrol("TLS: kayıt gövdesindeki 23 baytı yanıltmıyor", !Akis(true, I([22, 3, 3, 0, 4, 23, 23, 23, 23]), S(Kayit(23, 19))).Tamamlandi);

        // Sonuç sınıflandırması: uyarı görüldüyse neden odur, kim önce kapattıysa o değil.
        Proxy.Sonuc Sn(bool t, bool iu, bool su, bool isf, bool st, bool k, long ses, bool? tls13 = true) => Proxy.Siniflandir(t, iu, su, isf, st, k, ses, tls13);
        Kontrol("sonuç: program uyarısı, sunucu önce kapatsa da programda", Sn(false, true, false, false, true, false, 0) == Proxy.Sonuc.ProgramUyari);
        Kontrol("sonuç: sunucu uyarısı", Sn(false, false, true, false, false, false, 0) == Proxy.Sonuc.SunucuUyari);
        Kontrol("sonuç: uyarı yok, sunucu RST", Sn(false, false, false, false, true, true, 0) == Proxy.Sonuc.SunucuKesti);
        Kontrol("sonuç: sunucunun devamı gelmedi", Sn(false, false, false, false, false, false, 3500) == Proxy.Sonuc.DevamiGelmedi);
        Kontrol("sonuç: program şifreli kayıt gönderip kapattı: bilinmiyor (hata değil)", Sn(false, false, false, true, false, false, 10) == Proxy.Sonuc.Bilinmiyor
            && Proxy.Aciklama(Proxy.Sonuc.Bilinmiyor, true) == null);
        Kontrol("sonuç: tamamlanmış bağlantının normal kapanışı ve sonradan RST", Sn(true, false, false, true, false, false, 0) == Proxy.Sonuc.Sorunsuz
            && Sn(true, false, false, true, true, true, 0) == Proxy.Sonuc.SonradanKesildi);
        Kontrol("sonuç: tamamlanmış bağlantıda normal kapanış uyarısı hata sayılmıyor", Sn(true, true, true, true, false, false, 0) == Proxy.Sonuc.Sorunsuz);
        // 1.5.2: TLS 1.3'te program şifreli kayıt gönderip sunucu kayıtsız kapatınca "bitmeden" denmez.
        Kontrol("sonuç (1.5.2): TLS 1.3 biletsiz sunucunun düzgün kapanışı belirsiz, 'el sıkışması bitmeden' değil",
            Sn(false, false, false, true, true, false, 0) == Proxy.Sonuc.KapanisBelirsiz && Sn(false, false, false, true, true, false, 0, null) == Proxy.Sonuc.KapanisBelirsiz
            && Proxy.Aciklama(Proxy.Sonuc.KapanisBelirsiz, true)?.Contains("bitmeden") == false);
        Kontrol("sonuç (1.5.2): TLS 1.2'de aynı durum el sıkışması bitmeden kapanış", Sn(false, false, false, true, true, false, 0, false) == Proxy.Sonuc.SunucuKapatti);
        Kontrol("sonuç (1.5.2): şifreli program kaydından sonra RST yine sunucu tarafı; TLS 1.3'te 'bitmeden' denmiyor, 1.2'de deniyor",
            Sn(false, false, false, true, true, true, 0) == Proxy.Sonuc.SunucuKesti
            && Proxy.Aciklama(Proxy.Sonuc.SunucuKesti, true, true) is string k13 && !k13.Contains("bitmeden") && k13.Contains("reddetmiş")
            && Proxy.Aciklama(Proxy.Sonuc.SunucuKesti, true, false)?.Contains("bitmeden") == true
            && Proxy.Aciklama(Proxy.Sonuc.SunucuKesti, false, true)?.Contains("bitmeden") == true);
        Kontrol("sonuç (1.5.2): TLS 1.3 sonradan kesilme 'veri aktarılırken' demiyor, reddi de olasılık sayıyor",
            Proxy.Aciklama(Proxy.Sonuc.SonradanKesildi, true, true) is string a13 && !a13.Contains("veri aktarılırken") && a13.Contains("red")
            && Proxy.Aciklama(Proxy.Sonuc.SonradanKesildi, true, false)?.Contains("el sıkışma kayıtları iki yönde") == true);

        // --- NO_PROXY ve güncelleyicinin proxy seçimi (hyper-util 0.1.21 sırası)
        string[] siteler = ["discord.com", "discordapp.com", "discordapp.net"];
        Discord.Siteler = siteler;
        Kontrol("NO_PROXY'den Discord'u kapsayanlar çıkıyor, gerisi kalıyor",
            Discord.NoProxySuz("localhost, .discord.com,*.discordapp.net,10.0.0.0/8,com,fe80::1,okul.test", siteler) == "localhost,10.0.0.0/8,fe80::1,okul.test");
        Kontrol("NO_PROXY=* tamamen çıkıyor, boş kalmıyor", Discord.NoProxySuz("*", siteler) == "localhost,127.0.0.1" && Discord.NoProxySuz(null, siteler) == "localhost,127.0.0.1");
        Kontrol("alt alan adı da kapsıyor", Discord.Kapsar("updates.discord.com", siteler) && !Discord.Kapsar("notdiscord.com", siteler));

        var ortam = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        { ["no_proxy"] = "discord.com,okul.test", ["REQUEST_METHOD"] = "GET", ["PATH"] = "x" };
        Discord.OrtamHazirla(ortam, 8881);
        Kontrol("açılan Discord'un ortamı düzeltiliyor", ortam["ALL_PROXY"] == "http://127.0.0.1:8881" && ortam["HTTPS_PROXY"] == "http://127.0.0.1:8881"
            && ortam["NO_PROXY"] == "okul.test" && !ortam.ContainsKey("REQUEST_METHOD") && ortam["PATH"] == "x");

        (bool, string?, string?) elle = (false, null, null);
        Discord.ElleProxy = () => elle;
        bool Tamam(params (string, string)[] d) => Discord.Degerlendir(d.ToDictionary(x => x.Item1, x => x.Item2, StringComparer.OrdinalIgnoreCase), 8881).Tamam;
        const string biz = "http://127.0.0.1:8881";
        var ayarsiz = Discord.Degerlendir(new Dictionary<string,string>(), 8881);
        var diger = Discord.Degerlendir(new Dictionary<string,string> { ["ALL_PROXY"] = "http://127.0.0.1:9000" }, 8881);
        var istek = Discord.Degerlendir(new Dictionary<string,string> { ["REQUEST_METHOD"] = "GET" }, 8881);
        Kontrol("bildirim: ayarsız süreç yalnız devirde uyarır", !ayarsiz.Bildirim && !ayarsiz.DevirUyarisi(false) && ayarsiz.DevirUyarisi(true));
        Kontrol("bildirim: başka proxy devirde de sessiz kalır", !diger.Tamam && !diger.Bildirim && !diger.DevirUyarisi(true));
        Kontrol("bildirim: uyarının dili kararı değiştirmez", (istek with { Uyari = diger.Uyari }).Bildirim
            && !(diger with { Uyari = "another proxy" }).Bildirim && (ayarsiz with { Uyari = "none" }).DevirUyarisi(true));
        Kontrol("güncelleyici: HTTPS_PROXY Altıgeçit", Tamam(("HTTPS_PROXY", biz), ("ALL_PROXY", biz)));
        Kontrol("güncelleyici: HTTPS_PROXY silinmiş, ALL_PROXY Altıgeçit", Tamam(("ALL_PROXY", biz)));
        Kontrol("güncelleyici: hiç değişken yok, doğrudan gidiyor", !Tamam());
        Kontrol("güncelleyici: REQUEST_METHOD varken proxy yok sayılıyor", !Tamam(("HTTPS_PROXY", biz), ("REQUEST_METHOD", "GET")));
        Kontrol("güncelleyici: NO_PROXY Discord'u kapsıyor", !Tamam(("HTTPS_PROXY", biz), ("NO_PROXY", "discord.com")));
        elle = (true, "127.0.0.1:40000", "<local>");
        Kontrol("güncelleyici: elle proxy açık, HTTPS_PROXY silinmişse elle proxy kazanıyor", !Tamam(("ALL_PROXY", biz)));
        Kontrol("güncelleyici: elle proxy açık ama HTTPS_PROXY duruyorsa Altıgeçit", Tamam(("HTTPS_PROXY", biz), ("ALL_PROXY", biz), ("NO_PROXY", "localhost")));
        elle = (true, "http=127.0.0.1:40000;https=127.0.0.1:40000", null);
        Kontrol("güncelleyici: protokole göre elle proxy ayrıştırılamıyor, ALL_PROXY kalıyor", Tamam(("ALL_PROXY", biz)));
        elle = (true, "127.0.0.1:40000", "*.discord.com;<local>");
        Kontrol("güncelleyici: NO_PROXY boşsa Windows istisnaları Discord'u atlatıyor", !Tamam(("HTTPS_PROXY", biz)));
        Kontrol("güncelleyici: Altıgeçit'in koyduğu NO_PROXY istisnaları devre dışı bırakıyor", Tamam(("HTTPS_PROXY", biz), ("NO_PROXY", "localhost,127.0.0.1")));
        elle = (true, "127.0.0.1:8881", null);
        Kontrol("güncelleyici: elle proxy Altıgeçit'in kendisiyse sorun yok", Tamam(("ALL_PROXY", biz)));

        Kontrol("güncelleyici: yalnızca cdn.discordapp.com istisnası güncelleyiciyi etkilemiyor (1.5.0 yanlış uyarı veriyordu)",
            Tamam(("HTTPS_PROXY", biz), ("NO_PROXY", "cdn.discordapp.com")));
        elle = (false, null, null);

        // NO_PROXY, hyper-util 0.1.21'in kuralıyla ve hedefe göre.
        string hedef = Discord.GuncellemeAdresi;
        Kontrol("NO_PROXY: cdn.discordapp.com güncelleyiciyi kapsamıyor", !Discord.NoProxyKapsar("cdn.discordapp.com", hedef));
        Kontrol("NO_PROXY: discord.com ve .discord.com alt adı kapsıyor", Discord.NoProxyKapsar("discord.com", hedef) && Discord.NoProxyKapsar(".discord.com", hedef));
        Kontrol("NO_PROXY: updates.discord.com tam ad kapsıyor", Discord.NoProxyKapsar("updates.discord.com", hedef));
        Kontrol("NO_PROXY: * her şeyi kapsıyor", Discord.NoProxyKapsar("localhost, *", hedef));
        Kontrol("NO_PROXY: ortam değişkeninde *.discord.com kapsamıyor (kütüphane joker tanımıyor)", !Discord.NoProxyKapsar("*.discord.com", hedef));
        Kontrol("NO_PROXY: Windows istisnasında *.discord.com kapsıyor (kütüphane *. temizliyor)", Discord.NoProxyKapsar("*.discord.com;<local>", hedef, windowsIstisnasi: true));
        Kontrol("NO_PROXY: notdiscord.com ve IP aralığı kapsamıyor", !Discord.NoProxyKapsar("notdiscord.com,10.0.0.0/8,127.0.0.1", hedef));
        Kontrol("NO_PROXY: IP hedefte aralık kuralı", Discord.NoProxyKapsar("10.0.0.0/8", "10.1.2.3") && !Discord.NoProxyKapsar("10.0.0.0/8", "11.1.2.3"));

        // Ortamdan yalnızca istenen değişkenler alınıyor (1.5.0 bütün ortamı belleğe alıyordu).
        var ortamBlogu = "=C:=C:\\x\0PATH=C:\\Windows\0GIZLI_ANAHTAR=abc123\0https_proxy=http://127.0.0.1:8881\0NO_PROXY=localhost\0\0";
        var alinan = Surec.OrtamAyristir(ortamBlogu, Discord.ProxyDegiskenleri);
        Kontrol("ortam: yalnızca dört proxy değişkeni tutuluyor", alinan.Count == 2 && alinan.ContainsKey("HTTPS_PROXY") && !alinan.ContainsKey("GIZLI_ANAHTAR") && !alinan.ContainsKey("PATH"));

        // Güncelleyici kaydı: zaman, yapı, sonuç, hata türü; kurulum kimliği ve adres tutulmaz.
        string Satir(string zaman, string seviye, string modul, string mesaj) => $"[2026-12-14 {zaman} +03:00] {seviye} [{modul}]: {mesaj}";
        string IstekSatiri(string z, string ad) => Satir(z, "INFO", "updater_client::api", $"Requesting manifest for HostIdentifier {{ name: {ad}, release_channel: STABLE, platform: WIN, arch: X64 }}, from Url {{ host: Some(Domain(\"updates.discord.com\")) }}");
        string HataSatiri(string z, int n) => Satir(z, "ERROR", "updater_client", $"Failed {n}: Other(Reqwest(reqwest::Error {{ kind: Request, url: \"https://updates.discord.com/distributions/app/manifests/latest?install_id=00000000-ornek&channel=stable&client_version=101316\", source: hyper_util::client::legacy::Error(Connect, Os {{ code: 10054, kind: ConnectionReset, message: \"Varolan bir bağlantı\" }}) }}))");
        var kayit = new[]
        {
            Satir("22:40:00.100000", "INFO", "updater", "Logging initialized"),
            IstekSatiri("22:40:00.200000", "APP"), Satir("22:40:00.500000", "INFO", "updater_client::install", "Already up to date. Nothing to do."),
            Satir("22:40:00.510000", "INFO", "updater_client::install", "Update to latest complete."),
            Satir("22:44:00.100000", "INFO", "updater", "Logging initialized"),
            IstekSatiri("22:44:00.200000", "APP"), HataSatiri("22:44:00.400000", 1),
            "[2026-12-14 22:44:", // yarım satır
            Satir("22:44:00.900000", "INFO", "updater", "Logging initialized"), // aynı saniyede ikinci oturum (yeniden başlatılan Discord)
            IstekSatiri("22:44:01.000000", "APP"), HataSatiri("22:49:12.866686", 25), IstekSatiri("22:49:25.643184", "APP"), HataSatiri("22:49:25.877727", 26),
            IstekSatiri("22:49:26.000000", "PHOENIX"), Satir("22:49:26.300000", "INFO", "updater_client::install", "Already up to date. Nothing to do."),
        };
        var oturumlar = DiscordKaydi.Ayristir(kayit);
        DateTime Zaman(string s) => DateTimeOffset.Parse($"2026-12-14T{s}+03:00").LocalDateTime;
        var bu = DiscordKaydi.Eslestir(oturumlar, Zaman("22:44:00.500"), []).Oturum;
        var durum = bu == null ? null : DiscordKaydi.Durum(bu, "APP");
        Kontrol("kayıt: Discord'un açılışından sonra başlayan oturum seçiliyor (aynı saniyedeki önceki oturum değil)", bu?.Baslangic == Zaman("22:44:00.900"));
        Kontrol("kayıt: arkadaştaki hata satırı: başarısız, ConnectionReset, 26. deneme", durum is { Basarili: false, Deneme: 26 } && durum.Ozet.Contains("ConnectionReset"), durum?.ToString() ?? "");
        Kontrol("kayıt: kurulum kimliği ve adres tutulmuyor", !oturumlar.SelectMany(o => o.Olaylar).Any(e => e.Ayrinti.Contains("00000000") || e.Ayrinti.Contains("http")));
        Kontrol("kayıt: APP ve PHOENIX ayrı", bu != null && DiscordKaydi.Durum(bu, "PHOENIX") is { Basarili: true, Ozet: "güncel" });
        Kontrol("kayıt: eski başarıdan sonra yeni başarısızlık: son oturumun sonucu", DiscordKaydi.EnSon(oturumlar, "APP") is { Basarili: false });
        Kontrol("kayıt: açılıştan sonra oturum yoksa eşleşme yok (bilinmiyor)", DiscordKaydi.Eslestir(oturumlar, Zaman("23:00:00"), []) is (null, false));
        Kontrol("kayıt: ilk oturum kendi sonucunu veriyor", DiscordKaydi.Durum(oturumlar[0], "APP") is { Basarili: true, Ozet: "güncel" });
        Kontrol("kayıt: sertifika ve tünel hataları ayrılıyor", DiscordKaydi.HataTuru("Os { code: -2146762487, kind: Uncategorized }").Yerel.Contains("sertifika")
            && DiscordKaydi.HataTuru("Error(Connect, TunnelUnsuccessful)").Yerel.Contains("TunnelUnsuccessful"));
        string kilitli = Path.Combine(Path.GetTempPath(), $"altigecit-kayit-{Guid.NewGuid():N}.log");
        File.WriteAllLines(kilitli, kayit);
        using (File.Open(kilitli, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Kontrol("kayıt: okunamayan dosya 'okunamadı' (null) veriyor", DiscordKaydi.Oku(kilitli) == null);
        Kontrol("kayıt: Discord dosyayı açık tutarken (paylaşımlı) okunabiliyor", DiscordKaydi.Oku(kilitli)?.Count == 3);
        File.Delete(kilitli);
        string bas = Path.Combine(Path.GetTempPath(), $"altigecit-baslatici-{Guid.NewGuid():N}.log");
        File.WriteAllLines(bas, ["selected C:\\D\\app-1.0.9273 from install-state: install-state newer", "bozuk", "selected C:\\D\\phoenix-2.0.101321 from install-state: equal last-write times"]);
        Kontrol("başlatıcı kaydı: son seçim okunuyor", DiscordKaydi.BaslaticiSecimi(bas)?.Klasor == "phoenix-2.0.101321");
        File.Delete(bas);

        // Paylaşılan bağlantı listesi: bilinen Discord adresleri ve Discord süreçleri adıyla, gerisi sayıyla.
        Istatistik.Kaydet(Istatistik.Al("discord.com", new Istatistik.KaynakBilgisi("Discord ağ süreci", new(Istatistik.Tur.Ag), 0, null)), s => s.Baglanti++);
        Istatistik.Kaydet(Istatistik.Al("okul-ozel.test", "ozel.exe"), s => s.Baglanti++);
        Istatistik.Kaydet(Istatistik.Al("discord.com", "tarayici-ozel.exe"), s => s.Baglanti++);
        string paylasilan = string.Join("\n", Istatistik.BaglantiSatirlari(true, ["discord.com"]));
        string yerel = string.Join("\n", Istatistik.BaglantiSatirlari(false, ["discord.com"]));
        Kontrol("özet: kullanıcının eklediği site ve Discord dışı program adı paylaşılmıyor",
            !paylasilan.Contains("okul-ozel") && !paylasilan.Contains("ozel.exe") && paylasilan.Contains("discord.com") && paylasilan.Contains("Discord ağ süreci")
            && paylasilan.Contains("başka bir program") && yerel.Contains("okul-ozel.test"), paylasilan.Replace("\n", " | "));

        // --- Kurulum dosya işleri
        string kok = Directory.CreateTempSubdirectory("altigecit-test-").FullName;
        try
        {
            string exe = Path.Combine(kok, "AltigecitLite.exe");
            GuvenliDosya.Degistir(exe, [1, 2, 3]);
            Kontrol("ilk kurulum yazılıyor", File.ReadAllBytes(exe).SequenceEqual(new byte[] { 1, 2, 3 }) && !File.Exists(exe + ".yeni"));
            GuvenliDosya.Degistir(exe, [4, 5]);
            Kontrol("güncellemede eski sürüm yedekleniyor", File.ReadAllBytes(exe).SequenceEqual(new byte[] { 4, 5 })
                && File.ReadAllBytes(GuvenliDosya.Yedek(exe)).SequenceEqual(new byte[] { 1, 2, 3 }));
            Kontrol("yeni sürüm açılamazsa eskisine dönülüyor", GuvenliDosya.GeriDon(exe) && File.ReadAllBytes(exe).SequenceEqual(new byte[] { 1, 2, 3 }));
            bool hata = false;
            using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.None)) // çalışan ya da kilitli sürüm
                try { GuvenliDosya.Degistir(exe, [9, 9, 9]); } catch (IOException) { hata = true; }
            Kontrol("değiştirilemeyen sürüm bozulmuyor, yarım dosya kalmıyor", hata && File.ReadAllBytes(exe).SequenceEqual(new byte[] { 1, 2, 3 }) && !File.Exists(exe + ".yeni"));

            var silme = GuvenliDosya.KendiniSilme(1234, @"C:\gecici\a'b", ["AltigecitLite-kaldir.exe"]).ArgumentList.Last();
            Kontrol("kaldırma yardımcısı kendi kopyasını PID'le bekleyip siliyor, ping ve -Recurse yok",
                silme.Contains("Wait-Process -Id 1234") && silme.Contains("'C:\\gecici\\a''b'") && !silme.Contains("ping") && !silme.Contains("Recurse"), silme);
        }
        finally { Directory.Delete(kok, recursive: true); }

        Yeni152();
        Yeni153();
        Yeni175();
        int bildirim = 0;
        void Say(string _, bool hata) => bildirim++;
        Proxy.Loglandi += Say;
        try
        {
            for (int i = 0; i <= 200; i++) Proxy.BirKezLogla($"deneme-{i}.test", "örnek");
            Proxy.BirKezLogla("deneme-200.test", "örnek");
            Proxy.BirKezLogla("deneme-0.test", "örnek");
            Kontrol("uzun oturumda yeni uyarı gelir ve yakın tekrar bastırılır", bildirim == 202);
        }
        finally { Proxy.Loglandi -= Say; }
        int onceki = Istatistik.Hepsi().Count;
        var ilk = Istatistik.Al("ilk.test", "örnek");
        Parallel.For(0, 301, i => Istatistik.Al($"ozel-{i}.test", "örnek"));
        var ozet = Istatistik.BaglantiSatirlari(true, []);
        Kontrol("sayaç sınırı görünür ve özel adlar gizli kalır", Istatistik.Hepsi().Count == 300 &&
            ReferenceEquals(ilk.Ana, Istatistik.Al("ilk.test", "örnek").Ana) &&
            ozet.Any(x => x.Contains($". {onceki + 2} bağlantı bu özete dahil değil")) && !ozet.Any(x => x.Contains("ozel-")));
        return kalan == 0 ? 0 : 1;
    }

    // 1.5.3: kurulum koruması. Gerçek kayıttaki dizi (21.12.2026, yalnızca zaman, yapı ve satır türü alındı) ve ondan türetilen durumlar.
    static void Yeni175()
    {
        Kontrol("alan adı (1.7.5): IP, bozuk ve çok uzun ad DNS'e geçmeden reddediliyor, gerçek adlar geçiyor",
            new[] { "discord.com", "a_b.discord.gg", "xn--rhqv96g.com", "tek" }.All(Proxy.AdGecerli)
            && !new[] { "1.1.1.1", "[::1]", "::1", "a\nb.discord.com", "a b.discord.com", "", string.Concat(Enumerable.Repeat("a.", 130)) + "com" }.Any(Proxy.AdGecerli));

        var n = DateTime.Now;
        var toplam = new Istatistik.Sayac { Son = n };
        toplam.Ekle(new() { Son = n.AddMinutes(-1), SonSorun = new("eski neden", "old reason") });
        bool ilk = toplam.SonSorun?.ToString() is not null && toplam.Son == n;
        toplam.Ekle(new() { Son = n.AddMinutes(1), SonSorun = new("yeni neden", "new reason") });
        Kontrol("istatistik (1.7.5): birleştirirken son sorunun nedeni sıraya bağlı kaybolmuyor", ilk && $"{toplam.SonSorun}" == "yeni neden");

        string k = Path.Combine(Path.GetTempPath(), "altigecit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(k);
        try
        {
            string exe = Path.Combine(k, "ALTIGECITLITE.EXE");
            File.WriteAllText(exe, "x");
            GuvenliDosya.SilmeSonucu sil;
            using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.None)) sil = GuvenliDosya.UygulamaDosyalariniSil(k, TimeSpan.Zero);
            Kontrol("silme (1.7.5): adı farklı harflerle yazılmış EXE tanınmayan dosya sayılmıyor", sil is { Silinemeyen.Count: 1, Korunan.Count: 0, ExeYok: false });
        }
        finally { Directory.Delete(k, true); }
    }

    static void Yeni153()
    {
        var gun = new DateTime(2026, 12, 21, 2, 51, 0);
        string Z(DateTime t) => new DateTimeOffset(t).ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz", System.Globalization.CultureInfo.InvariantCulture);
        string S(double sn, string m, string seviye = "INFO") => $"[{Z(gun.AddSeconds(sn))}] {seviye} [updater]: {m}";
        string Ist(double sn, string ad) => S(sn, $"Requesting manifest for HostIdentifier {{ name: {ad}, release_channel: STABLE }}");
        string Kur(double sn, string ad) => S(sn, $"Host to be installed: HostTaskIdentifier {{ version: HostVersionIdentifier {{ host: HostIdentifier {{ name: {ad} }} }} }}");
        string Hata(double sn, int k) => S(sn, $"Failed {k}: Other(Reqwest(reqwest::Error {{ kind: Request, url: \"https://updates.discord.com/distributions/app/manifests/latest\", source: Os {{ code: 10054, kind: ConnectionReset }} }}))", "ERROR");
        const string Guncel = "Already up to date. Nothing to do.", Tamam = "Update to latest complete.";
        var on = TimeSpan.FromMinutes(10);
        string? Suren(IEnumerable<string> satirlar, double sn, double calisandan) =>
            DiscordKaydi.SurenKurulum(DiscordKaydi.Ayristir(satirlar), gun.AddSeconds(sn), on, gun.AddSeconds(calisandan));

        string[] gercek =
        [
            S(9.0, "Logging initialized"), Ist(9.9, "APP"), S(10.4, "Logging initialized"), Ist(10.4, "APP"), S(18.0, Tamam), Ist(18.7, "APP"),
            S(19.9, "Preparing installation tasks."), Kur(19.9, "APP"), S(24.0, "Finishing pending installation."), S(24.1, Tamam), Ist(24.2, "PHOENIX"),
            S(26.0, "Preparing installation tasks."), Kur(26.1, "PHOENIX"), S(40.0, "Stopping phoenix updater: updater destroyed"),
            S(55.0, "Stopping app updater: updater destroyed"), // Discord kurulum sürerken kapatıldı
            S(168.0, "Logging initialized"), Ist(168.1, "APP"), Hata(187, 0), Ist(190, "APP"), Hata(220, 1),
        ];
        var turkceOlaylar = DiscordKaydi.Ayristir(gercek).SelectMany(o => o.Olaylar).ToArray();
        try
        {
            Dil.Ingilizce = true;
            var ingilizceOlaylar = DiscordKaydi.Ayristir(gercek).SelectMany(o => o.Olaylar).ToArray();
            Kontrol("dil güncelleme kaydının yorumunu ve kurulum korumasını değiştirmez",
                turkceOlaylar.Length > 0 && ingilizceOlaylar.Select(o => (o.Aile, o.Tur, o.Deneme, o.Zaman))
                    .SequenceEqual(turkceOlaylar.Select(o => (o.Aile, o.Tur, o.Deneme, o.Zaman))) &&
                Kadar(20) == "APP" && Kadar(27) == "PHOENIX" && Kadar(168) == "yok");
        }
        finally { Dil.Ingilizce = false; }
        string Kadar(double sn) => Suren(gercek.Where(s => DateTimeOffset.Parse(s[1..34]).LocalDateTime <= gun.AddSeconds(sn)), sn, sn < 168 ? -7200 : 168) ?? "yok";
        Kontrol("koruma (1.5.3): gerçek kayıt: eski Discord çalışırken Phoenix kurulumu korunuyor", Kadar(20) == "APP" && Kadar(27) == "PHOENIX" && Kadar(50) == "PHOENIX",
            $"({Kadar(20)}, {Kadar(27)}, {Kadar(50)})");
        Kontrol("koruma (1.5.3): gerçek kayıt: yeni açılan Discord'da (02:53:48) hiçbir an koruma yok", Enumerable.Range(168, 600).All(sn => Kadar(sn) == "yok"));
        Kontrol("koruma (1.5.3): gerçek kayıt: aynı izler açılış zamanına bakılmadan 1.5.2'deki gibi 10 dakika koruyor (testin kendisi hatayı görüyor)",
            Suren(gercek, 300, -7200) == "PHOENIX" && Suren(gercek, 640, -7200) == null);

        // Aynı oturumda bir yapı kurulurken öbürünün "güncel" + adsız "complete" satırları.
        foreach (var (kurulan, oteki) in new[] { ("APP", "PHOENIX"), ("PHOENIX", "APP") })
        {
            string[] ic = [S(0, "Logging initialized"), Ist(1, kurulan), Kur(2, kurulan), Ist(3, oteki), S(4, Guncel), S(5, Tamam)];
            var o = DiscordKaydi.Ayristir(ic)[0];
            Kontrol($"günlük (1.5.3): {kurulan} kurulurken {oteki} için gelen adsız 'complete' {kurulan} kurulumunu bitirmiyor",
                Suren(ic, 30, -60) == kurulan && DiscordKaydi.Durum(o, kurulan) is { Suruyor: true, Basarili: null } && DiscordKaydi.Durum(o, oteki)?.Ozet == "güncel"
                && Suren(ic, 700, -60) == null, $"{DiscordKaydi.Durum(o, kurulan)} {DiscordKaydi.Durum(o, oteki)}");
        }
        string[] sirali = [S(0, "Logging initialized"), Ist(1, "APP"), Kur(2, "APP"), S(8, Tamam), Ist(9, "PHOENIX"), S(10, Guncel), S(11, Tamam)];
        var so = DiscordKaydi.Ayristir(sirali)[0];
        Kontrol("günlük (1.5.3): sıralı gerçek düzende kurulum bitiyor ve iki yapının sonucu kesin",
            Suren(sirali, 12, -60) == null && DiscordKaydi.Durum(so, "APP")?.Ozet == "güncelleme kuruldu" && DiscordKaydi.Durum(so, "PHOENIX")?.Ozet == "güncel");

        // UDP: ertelenen Discord'a dokunmadan önce görüşme olup olmadığı.
        HashSet<int> ben = [Environment.ProcessId];
        bool? once = Surec.UdpVar(ben), dort, alti;
        using (new System.Net.Sockets.UdpClient(0, System.Net.Sockets.AddressFamily.InterNetwork)) dort = Surec.UdpVar(ben);
        using (new System.Net.Sockets.UdpClient(0, System.Net.Sockets.AddressFamily.InterNetworkV6)) alti = Surec.UdpVar(ben);
        Kontrol("UDP (1.5.3): süreçte açık UDP soketi görülüyor (IPv4 ve IPv6), yokken yok", once == false && dort == true && alti == true && Surec.UdpVar(ben) == false, $"({once} {dort} {alti})");
    }

    // 1.5.2: 1.5.1 incelemesindeki bulguların regresyon testleri. Her biri 1.5.1'de yanlış sonuç veriyordu
    // (aynı girdilerle ayrı bir düzenekte 1.5.1 koduyla denendi).
    static void Yeni152()
    {
        // --- P5: TLS kaydı ancak gövdesi tamamen gelince sayılır (önceden başlık gelince sayaç ilerliyordu).
        static byte[] Baslik(byte tur, int boy) => [tur, 3, 3, (byte)(boy >> 8), (byte)boy];
        foreach (bool on3 in new[] { false, true })
            foreach (bool sunucuSon in new[] { true, false })
            {
                if (on3 && !sunucuSon) continue; // 1.3'te programın kaydı aşağıda ayrı denenir
                // Son kaydı (40 bayt gövdeli) önce başlıkla, sonra 39 baytla, sonra son baytla ver; o kayıttan önceki her şey tam.
                var a = new Proxy.Aktarim(on3);
                int tamamSayisi = 0;
                a.Tamamlaninca = () => tamamSayisi++;
                void Ver(bool sunucudan, byte[] b) { if (sunucudan) a.Sunucu(b); else a.Istemci(b); }
                if (on3) Ver(false, [.. Baslik(23, 4), 1, 2, 3, 4]); // programın şifreli kaydı tam
                else
                {
                    Ver(!sunucuSon, [.. Baslik(20, 1), 1, .. Baslik(22, 4), 1, 2, 3, 4]); // öbür yönün CCS ve el sıkışması tam
                    Ver(sunucuSon, [.. Baslik(20, 1), 1]);
                }
                byte[] son = [.. Baslik(on3 ? (byte)23 : (byte)22, 40), .. new byte[40]];
                Ver(sunucuSon, son[..4]);
                bool dort = a.Tamamlandi;
                Ver(sunucuSon, son[4..5]);
                bool bas0 = a.Tamamlandi;
                Ver(sunucuSon, son[5..44]);
                bool g39 = a.Tamamlandi;
                Ver(sunucuSon, son[44..]);
                Kontrol($"TLS (1.5.2): {(on3 ? "1.3" : "1.2")} {(sunucuSon ? "sunucunun" : "programın")} son kaydı: başlık 4/5, 5/5 ve gövde 39/40'ta sayılmıyor, 40/40'ta bir kez",
                        !dort && !bas0 && !g39 && a.Tamamlandi && tamamSayisi == 1, $"({dort} {bas0} {g39} {a.Tamamlandi} {tamamSayisi})");
            }
        // 1.3, programın kaydı yarımken (başlık tam, gövde 0/40) sunucudan tam şifreli kayıt: tamamlanma değil. Gövde bitince ve sunucudan
        // yeni bir kayıt gelince bir kez.
        var yarim = new Proxy.Aktarim(true);
        int yarimSayi = 0;
        yarim.Tamamlaninca = () => yarimSayi++;
        byte[] ik = [.. Baslik(23, 40), .. new byte[40]];
        yarim.Istemci(ik[..5]);
        yarim.Sunucu([.. Baslik(23, 2), 1, 2]);
        bool yarimdaTamam = yarim.Tamamlandi;
        yarim.Istemci(ik[5..44]);
        yarim.Sunucu([.. Baslik(23, 2), 1, 2]);
        bool otuzDokuz = yarim.Tamamlandi;
        yarim.Istemci(ik[44..]);
        yarim.Sunucu([.. Baslik(23, 2), 1, 2]);
        Kontrol("TLS (1.5.2): 1.3 programın son kaydı: başlık 5/5 ve gövde 39/40'ta sayılmıyor, 40/40'tan sonra bir kez",
            !yarimdaTamam && !otuzDokuz && yarim.Tamamlandi && yarimSayi == 1, $"({yarimdaTamam} {otuzDokuz} {yarim.Tamamlandi} {yarimSayi})");
        var gecikme = new Proxy.Aktarim(true);
        gecikme.Istemci([.. Baslik(23, 2), 1, 2]);
        gecikme.Sunucu(Baslik(23, 40));
        Kontrol("TLS (1.5.2): gövdesi gelmeden kapanan sunucu kaydı tamamlanma sayılmıyor (iki yönde de bekleniyor)", !gecikme.Tamamlandi);
        var bos = new Proxy.Aktarim(true);
        bos.Istemci(Baslik(23, 0)); bos.Sunucu(Baslik(23, 0));
        Kontrol("TLS (1.5.2): gövdesiz (0 bayt) kayıt başlıkla tamam sayılıyor", bos.Tamamlandi);

        // Sayaç sürüme göre ayrı: TLS 1.2 el sıkışma kaydı, 1.3 şifreli kayıt, sürüm bilinmiyor ayrı.
        var tlsSayac = new Istatistik.Sayac();
        tlsSayac.TlsTamam(false); tlsSayac.TlsTamam(true); tlsSayac.TlsTamam(true); tlsSayac.TlsTamam(null);
        string tlsMetin = Istatistik.TlsOzeti(tlsSayac);
        Kontrol("TLS (1.5.2): sayaç sürüme göre ayrı yazılıyor, 'TLS tamamlandı' denmiyor",
            tlsMetin.Contains("TLS 1.2: 1 el sıkışma kaydı iki yönde") && tlsMetin.Contains("TLS 1.3: 2 iki yönde şifreli kayıt")
            && tlsMetin.Contains("sürümü bilinmiyor: 1") && !tlsMetin.Contains("tamamlandı"), tlsMetin);

        // --- P2: güncelleyici bağlantıları süreç başına.
        var t0 = DateTime.Now.AddMinutes(-3);
        var ilk = new Istatistik.KaynakBilgisi("Discord ana süreç", new(Istatistik.Tur.Ana), 4100, t0);
        var ilkSayac = Istatistik.Al(Discord.GuncellemeAdresi, ilk);
        Istatistik.Kaydet(ilkSayac, s => { s.Baglanti++; s.TlsTamam(false); });
        Istatistik.Kaydet(Istatistik.Al(Discord.GuncellemeAdresi, ilk), s => { s.Baglanti++; s.TlsTamam(false); });
        Kontrol("gözlem (1.5.2): ilk sürecin kendi bağlantıları", Istatistik.GuncelleyiciOzeti(4100, t0).StartsWith($"{Discord.GuncellemeAdresi}: 2 bağlantı"),
            Istatistik.GuncelleyiciOzeti(4100, t0));
        Thread.Sleep(20);
        var t1 = DateTime.Now;
        string ikinci = Istatistik.GuncelleyiciOzeti(4200, t1);
        Kontrol("gözlem (1.5.2): ikinci süreç hiç bağlanmadıysa ilkinin bağlantıları ona yazılmıyor",
            ikinci == $"{Discord.GuncellemeAdresi} bu Discord oturumunda henüz gözlenmedi", ikinci);
        Thread.Sleep(20);
        Istatistik.Kaydet(ilkSayac, s => s.ErkenKesildi++); // eski süreçten geç gelen kapanış
        string gec = Istatistik.GuncelleyiciOzeti(4200, t1);
        Kontrol("gözlem (1.5.2): eski süreçten geç gelen kapanış yeni sürecin gözlemini değiştirmiyor, ayrıca doğrulanmamış diye yazılıyor",
            gec.StartsWith($"{Discord.GuncellemeAdresi} bu Discord oturumunda henüz gözlenmedi") && gec.Contains("bu oturuma ait olduğu doğrulanmadı"), gec);
        Kontrol("gözlem (1.5.2): aynı PID farklı açılış zamanıyla eşleşmiyor",
            Istatistik.GuncelleyiciOzeti(4100, t0.AddSeconds(1)).Contains("henüz gözlenmedi"));
        Istatistik.Kaydet(Istatistik.Al(Discord.GuncellemeAdresi, new Istatistik.KaynakBilgisi("Discord ana süreç", new(Istatistik.Tur.Ana), 4200, t1)), s => { s.Baglanti++; s.TlsTamam(false); });
        Kontrol("gözlem (1.5.2): ikinci süreç bağlanınca yalnızca kendi bağlantısı", Istatistik.GuncelleyiciOzeti(4200, t1).StartsWith($"{Discord.GuncellemeAdresi}: 1 bağlantı"),
            Istatistik.GuncelleyiciOzeti(4200, t1));

        // --- P3: paylaşılan özette program ve adres adları yalnızca bilinen kümelerden.
        Istatistik.Kaydet(Istatistik.Al("discord.com", "DiscordYardimci-Ozel.exe"), s => s.Baglanti++);
        Istatistik.Kaydet(Istatistik.Al("ozel-test.discord.com", new Istatistik.KaynakBilgisi("Discord ağ süreci", new(Istatistik.Tur.Ag), 0, null)), s => s.Baglanti++);
        Istatistik.Kaydet(Istatistik.Al("ikinci-ozel.discord.com", new Istatistik.KaynakBilgisi("Discord ağ süreci", new(Istatistik.Tur.Ag), 0, null)), s => s.Baglanti++);
        string[] varsayilan = ["discord.com", "discord.gg", "discord.media", "discordapp.com", "discordapp.net"];
        string pay = string.Join("\n", Istatistik.BaglantiSatirlari(true, varsayilan, enFazla: 100));
        string yer = string.Join("\n", Istatistik.BaglantiSatirlari(false, varsayilan, enFazla: 100));
        Kontrol("özet (1.5.2): 'Discord' ile başlayan ilgisiz program adı paylaşılmıyor", !pay.Contains("DiscordYardimci") && yer.Contains("DiscordYardimci-Ozel.exe"), pay.Replace("\n", " | "));
        Kontrol("özet (1.5.2): bilinen sitenin tanınmayan alt adları '*.discord.com' olarak birleşiyor, bilinen adresler korunuyor",
            !pay.Contains("ozel-test") && !pay.Contains("ikinci-ozel") && pay.Contains("*.discord.com  ← Discord ağ süreci") && pay.Contains(Discord.GuncellemeAdresi)
            && yer.Contains("ozel-test.discord.com"), pay.Replace("\n", " | "));
        Kontrol("özet (1.5.2): izinli etiket listesi", new Istatistik.KaynakTuru(Istatistik.Tur.Renderer).Etiket == "Discord renderer süreci"
            && new Istatistik.KaynakTuru((Istatistik.Tur)999).Etiket == "başka bir program"
            && new Istatistik.KaynakTuru(Istatistik.Tur.Ana, true).Etiket == "Discord (Phoenix) ana süreç");
        Kontrol("özet: yerel ad paylaşım türünü belirlemez", Istatistik.Al("discord.com", "Discord ağ süreci").Ana.TurKodu.Kod == Istatistik.Tur.Diger
            && new Istatistik.KaynakBilgisi("personal.exe", new(Istatistik.Tur.Ag), 0, null).Paylasim == "Discord ağ süreci");

        // --- P4: güncelleyici günlüğü.
        string Z(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss.ffffff zzz", System.Globalization.CultureInfo.InvariantCulture);
        string S(DateTime t, string m, string seviye = "INFO") => $"[{Z(t)}] {seviye} [updater_client::install]: {m}";
        string Bas(DateTime t) => $"[{Z(t)}] INFO [updater]: Logging initialized";
        string Ist(DateTime t, string ad) => $"[{Z(t)}] INFO [updater_client::api]: Requesting manifest for HostIdentifier {{ name: {ad}, release_channel: STABLE }}";
        string Kur(DateTime t, string ad) => S(t, $"Host to be installed: HostTaskIdentifier {{ version: HostVersionIdentifier {{ host: HostIdentifier {{ name: {ad} }} }} }}");
        var n = DateTime.Now.AddMinutes(-2);
        var g1 = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Kur(n.AddSeconds(1), "APP"), Bas(n.AddSeconds(30)), Ist(n.AddSeconds(31), "PHOENIX"),
            S(n.AddSeconds(32), "Already up to date. Nothing to do."), S(n.AddSeconds(33), "Update to latest complete.")]);
        Kontrol("günlük (1.5.2): APP kurulurken yeni oturumda PHOENIX bitince APP koruması sürüyor", DiscordKaydi.SurenKurulum(g1, DateTime.Now, TimeSpan.FromMinutes(10)) == "APP");
        Kontrol("günlük (1.5.2): koruma 10 dakikadan eski kurulum izinde bitiyor", DiscordKaydi.SurenKurulum(g1, DateTime.Now.AddMinutes(11), TimeSpan.FromMinutes(10)) == null);
        var g1b = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Kur(n.AddSeconds(1), "APP"), S(n.AddSeconds(5), "Update to latest complete."),
            Bas(n.AddSeconds(30)), Ist(n.AddSeconds(31), "PHOENIX")]);
        Kontrol("günlük (1.5.2): APP kurulumu 'complete' ile bitince koruma kalkıyor ve sonuç 'güncelleme kuruldu'",
            DiscordKaydi.SurenKurulum(g1b, DateTime.Now, TimeSpan.FromMinutes(10)) == null && DiscordKaydi.Durum(g1b[0], "APP")?.Ozet == "güncelleme kuruldu");
        var g2 = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), S(n.AddSeconds(1), "Update to latest complete.")]);
        Kontrol("günlük (1.5.2): kurulum görülmeden gelen 'complete' denetim tamamlandı, 'kuruldu' değil", DiscordKaydi.Durum(g2[0], "APP")?.Ozet == "denetim tamamlandı");
        var g3 = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Ist(n.AddSeconds(1), "PHOENIX"), S(n.AddSeconds(2), "Already up to date. Nothing to do."),
            S(n.AddSeconds(3), "Update to latest complete.")]);
        var a3 = DiscordKaydi.Durum(g3[0], "APP"); var p3 = DiscordKaydi.Durum(g3[0], "PHOENIX");
        Kontrol("günlük (1.5.2): iç içe iki istek, adsız sonuç: ikisine de kesin sonuç yazılmıyor",
            a3 is { Basarili: null } && p3 is { Basarili: null } && a3.Ozet.Contains("belli değil") && p3.Ozet.Contains("belli değil"), $"{a3} {p3}");
        var g3b = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Ist(n.AddSeconds(1), "PHOENIX"), S(n.AddSeconds(2), "Already up to date. Nothing to do."),
            Kur(n.AddSeconds(3), "PHOENIX"), S(n.AddSeconds(4), "Update to latest complete."), S(n.AddSeconds(5), "Already up to date. Nothing to do.")]);
        // 1.5.3: "complete" burada APP'nin de olabilir (ilk adsız "Already up to date" onunsa): PHOENIX bitti sayılmıyor.
        Kontrol("günlük (1.5.3): PHOENIX kurulurken belirsiz 'complete' onu bitirmiyor; sonraki 'güncel' yalnızca APP'nin olabilir",
            DiscordKaydi.Durum(g3b[0], "PHOENIX") is { Suruyor: true, Basarili: null } && DiscordKaydi.Durum(g3b[0], "APP") is { Basarili: true, Ozet: "güncel" },
            $"{DiscordKaydi.Durum(g3b[0], "PHOENIX")} {DiscordKaydi.Durum(g3b[0], "APP")}");
        var g3c = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Ist(n.AddSeconds(1), "PHOENIX"), S(n.AddSeconds(2), "Preparing installation tasks")]);
        Kontrol("günlük (1.5.2): iç içe isteklerde adsız kurulum satırı iki yapıyı da korumaya alıyor",
            DiscordKaydi.Durum(g3c[0], "APP")?.Suruyor == true && DiscordKaydi.Durum(g3c[0], "PHOENIX")?.Suruyor == true
            && DiscordKaydi.SurenKurulum(g3c, DateTime.Now, TimeSpan.FromMinutes(10)) != null);
        var g4 = DiscordKaydi.Ayristir([S(n, "Already up to date. Nothing to do."), Ist(n, "APP"), Bas(n.AddSeconds(1)), Ist(n.AddSeconds(2), "APP"),
            S(n.AddSeconds(3), "Already up to date. Nothing to do.")]);
        Kontrol("günlük (1.5.2): başı kesik günlükte ilk oturumun yarısı atlanıyor", g4.Count == 1 && DiscordKaydi.Durum(g4[0], "APP")?.Ozet == "güncel");
        Kontrol("günlük (1.5.2): dönmüş (boş) günlükte sonuç yok", DiscordKaydi.Ayristir([]).Count == 0 && DiscordKaydi.EnSon([], "APP") == null);
        string Hata(DateTime t, int k, string tur) => S(t, $"Failed {k}: Other(Reqwest(reqwest::Error {{ kind: Request, url: \"https://updates.discord.com/distributions/app/manifests/latest\", source: Os {{ code: 1, kind: {tur} }} }}))", "ERROR");
        var g5 = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Hata(n.AddSeconds(1), 1, "ConnectionReset"), Hata(n.AddSeconds(2), 2, "TimedOut"),
            Hata(n.AddSeconds(3), 3, "ConnectionReset"), S(n.AddSeconds(4), "Already up to date. Nothing to do."), S(n.AddSeconds(5), "Update to latest complete.")]);
        Kontrol("günlük (1.5.2): art arda üç deneme sonra başarı: son durum güncel", DiscordKaydi.Durum(g5[0], "APP") is { Basarili: true, Ozet: "güncel" });
        var g6 = DiscordKaydi.Ayristir([Bas(n), Ist(n, "APP"), Hata(n.AddSeconds(1), 4, "DenemeOzelAd")]);
        var d6 = DiscordKaydi.Durum(g6[0], "APP");
        Kontrol("günlük (1.5.2): tanımsız hata türü paylaşımda genel etikete iniyor, tanımlı türler kalıyor",
            d6 is { Ozet: "DenemeOzelAd", OzetPaylasim: "tanımsız bir hata türü" } && DiscordKaydi.HataTuru("kind: NotConnected }").Paylasim == "NotConnected"
            && DiscordKaydi.HataTuru("kind: ConnectionReset }").Paylasim.Contains("ConnectionReset"), d6?.ToString() ?? "");
        // Oturum eşleştirme: iki asıl Discord ve ikisinden de sonra başlayan tek oturum.
        var ot = new List<DiscordKaydi.Oturum> { new(n.AddSeconds(20), []) };
        var e1 = DiscordKaydi.Eslestir(ot, n, [n.AddSeconds(10)]);
        var e2 = DiscordKaydi.Eslestir(ot, n.AddSeconds(10), [n]);
        Kontrol("eşleşme (1.5.2): iki aday aynı oturuma uyuyorsa önceki aday belirsiz, sonra açılan eşleşiyor", e1 is (null, true) && e2.Oturum == ot[0] && !e2.Belirsiz);
        Kontrol("eşleşme (1.5.2): aynı anda açılan iki aday ikisi de belirsiz", DiscordKaydi.Eslestir(ot, n, [n]) is (null, true));
        Kontrol("eşleşme (1.5.2): oturumdan sonra açılan başka Discord eşleşmeyi bozmuyor", DiscordKaydi.Eslestir(ot, n, [n.AddSeconds(30)]).Oturum == ot[0]);

        // --- P7: başlatıcı günlüğünün yaşı seçimin tarihi değil: ilgisiz satır yaşı sıfırlıyor, ekran bunu söylemeli.
        Kontrol("klasör (1.5.2): sürüm biçimi", Discord.KlasorYapisi("app-1.0.9273")?.Yapi == Discord.Yapi.Klasik && Discord.KlasorYapisi("phoenix-2.0.101321")?.Yapi == Discord.Yapi.Phoenix
            && Discord.KlasorYapisi("app-ozel-ad") == null && Discord.KlasorYapisi("app-1") == null && Discord.KlasorYapisi("app-1.0.0.0.0") == null && Discord.KlasorYapisi("phoenix-2.0.1-ozel") == null);
    }
}
