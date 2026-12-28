// Tanılama ekranında yerel bilgiler, kopyalanan metinde ise paylaşım özeti bulunur.
// Özette klasör yolu, PID, kullanıcının eklediği siteler, Discord dışındaki
// program adları, ortam değişkenlerinin değerleri ve işletim sisteminin ham hata metinleri yazılmaz. Doğrulanamayan her şey
// "bilinmiyor" olarak yazılır. Ayrıntılı görünüm yalnızca bu bilgisayarda bakmak içindir, panoya kopyalanmaz.

using System.Reflection;
using System.Text;

static class Tani
{
    static readonly DateTime acilis = DateTime.Now;

    // paylasim: panoya kopyalanan ve ekranda varsayılan olarak gösterilen özet. Klasör yolu, PID, kullanıcının eklediği siteler ve
    // Discord dışındaki program adları yok. Ayrıntılı görünüm yalnızca bu bilgisayarda bakmak için.
    public static string Rapor(int port, bool yakalama, string[]? dnsDenemesi, bool paylasim)
    {
        var r = new StringBuilder();
        void Baslik(string b) => r.AppendLine().AppendLine(b);
        void Satir(string ad, string deger) => r.AppendLine($"  {ad,-28} {deger}");

        r.AppendLine(string.Format(Dil.Sec("ALTIGEÇİT LITE TANILAMA  {0:dd.MM.yyyy HH:mm:ss}", "ALTIGEÇİT LITE DIAGNOSTICS  {0:dd.MM.yyyy HH:mm:ss}"), DateTime.Now) + (paylasim ? "" : Dil.Sec("  (AYRINTILI, yalnızca bu bilgisayar için)", "  (LOCAL DETAILS, this PC only)")));
        Satir(Dil.Sec("Sürüm", "Version"), Application.ProductVersion);
        if (!paylasim && typeof(Tani).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "KaynakKimligi")?.Value is string kimlik)
            Satir(Dil.Sec("Kaynak kimliği", "Source ID"), kimlik);
        Satir(Dil.Sec("Yerel proxy", "Local proxy"), string.Format(Dil.Sec("127.0.0.1:{0}, {1} açık", "127.0.0.1:{0}, up {1}"), port, Sure(DateTime.Now - acilis)));

        Baslik("WINDOWS");
        try
        {
            var (bayrak, adres) = WinInet.Oku();
            Satir(Dil.Sec("Otomatik proxy (PAC)", "Automatic proxy (PAC)"), (bayrak & 4) == 0 ? Dil.Sec("kapalı", "off") : adres == SistemProxy.Adres(port) ? Dil.Sec("Altıgeçit Lite'ta", "points to Altıgeçit Lite")
                : adres == null ? Dil.Sec("açık ama adres yok", "enabled without an address") : Dil.Sec("BAŞKA BİR ADRESTE", "DIFFERENT ADDRESS"));
        }
        catch (System.ComponentModel.Win32Exception) { Satir(Dil.Sec("Otomatik proxy (PAC)", "Automatic proxy (PAC)"), Dil.Sec("okunamadı", "could not read")); }
        var (elleAcik, elleSunucu, _) = Discord.ElleProxy();
        Satir(Dil.Sec("Elle girilen proxy", "Manual proxy"), !elleAcik || string.IsNullOrWhiteSpace(elleSunucu) ? Dil.Sec("kapalı", "off") : string.Format(Dil.Sec("AÇIK ({0})", "ON ({0})"), Discord.ProxyYeri(elleSunucu, port)));
        // Altıgeçit Lite'ın ortamı: Discord'u kendi ikonundan açınca da aynısı geçerlidir (ikisi de Windows'tan alır).
        var cakisma = new List<string>();
        if (Discord.NoProxyKapsar(Environment.GetEnvironmentVariable("NO_PROXY"), Discord.GuncellemeAdresi)) cakisma.Add(string.Format(Dil.Sec("NO_PROXY {0} adresini kapsıyor", "NO_PROXY includes {0}"), Discord.GuncellemeAdresi));
        if (Environment.GetEnvironmentVariable("REQUEST_METHOD") != null) cakisma.Add(Dil.Sec("REQUEST_METHOD var", "REQUEST_METHOD is set"));
        foreach (string ad in new[] { "HTTPS_PROXY", "ALL_PROXY" })
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ad))) cakisma.Add(string.Format(Dil.Sec("{0} tanımlı", "{0} is set"), ad));
        Satir(Dil.Sec("Proxy değişkenleri", "Proxy variables"), cakisma.Count == 0 ? Dil.Sec("yok", "none") : string.Join(", ", cakisma) + Dil.Sec(" (Altıgeçit Lite'ın açtığı Discord'da düzeltilir)", " (corrected for Discord started by Lite)"));
        var (degisiklik, sonDegisiklik) = Istatistik.AgDegisiklikleri;
        Satir(Dil.Sec("Ağ değişikliği", "Network changes"), degisiklik == 0 ? Dil.Sec("yok", "none") : string.Format(Dil.Sec("{0} kez, son {1:HH:mm:ss}", "{0}, last {1:HH:mm:ss}"), degisiklik, sonDegisiklik));

        Baslik("DISCORD");
        try
        {
            foreach (var (ad, deger) in Discord.TaniSatirlari(port, yakalama, paylasim)) Satir(ad, deger);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Satir("Discord", Dil.Sec("okunamadı", "could not read")); }

        Baslik(Dil.Sec("BAĞLANTILAR (Altıgeçit Lite açıldığından beri)", "CONNECTIONS (since Lite started)"));
        foreach (string s in Istatistik.BaglantiSatirlari(paylasim, Siteler.Varsayilan)) r.AppendLine(s);

        Baslik("DNS");
        foreach (string d in dnsDenemesi ?? Dns.Durumlar()) r.AppendLine($"  {d}");
        Satir(Dil.Sec("Önbellekteki adres", "Cached addresses"), $"{Dns.KayitSayisi}");
        if (dnsDenemesi == null) r.AppendLine(Dil.Sec("  (Sunucuları şimdi denemek için \"Yenile\"ye bas.)", "  (Select “Refresh and test DNS” to check the servers now.)"));
        return r.ToString();
    }

    static string Sure(TimeSpan t) => t.TotalHours >= 1 ? string.Format(Dil.Sec("{0} sa {1} dk", "{0} h {1} min"), (int)t.TotalHours, t.Minutes) : string.Format(Dil.Sec("{0} dk", "{0} min"), (int)t.TotalMinutes);
}
