// Windows'ta değiştirilen tek ayar: kullanıcının otomatik proxy (PAC) adresi. Burada ne zaman değişeceğine karar verilir.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

static class SistemProxy
{
    const int PacAcik = 4; // PROXY_TYPE_AUTO_PROXY_URL
    static readonly Lock kilit = new();
    static int eskiBayrak;
    static string? eskiAdres, bizim;

    // Zorla kapatılırsa sonraki açılış önceki ayarı buradan bulur.
    // v3: Windows DPAPI (CurrentUser) ile korunan v2 kaydı. Eski iki biçim yalnızca okunur.
    // İç satırlar: "v2", Lite'ın uyguladığı PAC adresi, önceki bayrak, önceki adres.
    // En eski biçimde yalnızca önceki bayrak ve adres vardı.
    const string Dosya = "eski-proxy.txt";
    public static string Adres(int port) => $"http://127.0.0.1:{port}/altigecit-lite.pac";
    const string Desen = @"^http://127\.0\.0\.1:[0-9]+/altigecit-lite\.pac\z"; // yalnızca Altıgeçit Lite'ın kullandığı adres
    public const string BozukOnEk = "eski-proxy.bozuk-"; // ayrıştırılamayan yedeklerin saklandığı dosyalar; kaldırırken de silinmez

    // Testler değiştirir.
    public static Func<string> BozukAdi = () => $"{BozukOnEk}{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt";

    // Pencereye iletilecek uyarılar (pencere henüz hazır olmayabilir; kuyrukta bekler).
    public static readonly ConcurrentQueue<string> Bildirimler = new();
    const string Baslik = "v3:", BozukBaslik = "v3-bozuk:";
    static readonly UTF8Encoding Utf8 = new(false, true);

    enum Durum { Yok, Gecerli, Bozuk }

    public static bool Ayarla(string url, Func<bool>? onay = null)
    {
        lock (kilit)
        {
            (eskiBayrak, eskiAdres) = WinInet.Oku();
            // Etkin adres önceki bir Altıgeçit Lite'tan mi kaldı? Kanıt: kayıttaki adresin aynısı olması ya da yalnızca Altıgeçit Lite'ın
            // kullandığı altigecit-lite.pac adı. Genel /proxy.pac adresi başka bir programın olabilir: kullanıcının sayılır.
            // Kalıntıysa kullanıcının asıl ayarı yalnızca kayıtta: kayıt okunamıyorsa Windows'a da kayda da dokunma, yedek kaybolmasın.
            bool kalinti = eskiAdres != null && Regex.IsMatch(eskiAdres, Desen);
            var (durum, kayit) = KayitOku();
            if (eskiAdres != null && (kalinti || durum == Durum.Gecerli && eskiAdres == kayit.Uygulanan))
            {
                bool gecerli = durum == Durum.Gecerli;
                eskiAdres = gecerli ? kayit.Adres : null;
                eskiBayrak = PacBirlestir(eskiBayrak, gecerli ? kayit.Bayrak : 0);
            }
            else if ((eskiBayrak & PacAcik) != 0)
            {
                // Onay beklenirken Windows ayarı değişmiş olabilir. Eski onayı yeni ayara uygulama.
                if (onay?.Invoke() != true) return false;
                if (WinInet.Oku() != (eskiBayrak, eskiAdres))
                    throw new IOException(Dil.Sec("Onay sırasında proxy ayarı değişti. Ayar korunuyor, yeniden dene.", "Proxy settings changed during confirmation. Your settings were kept. Try again."));
            }
            // İzin verilmeden eski dosyaya dokunma. Ayrıştırılamayan eski kaydı ayrıca koru.
            if (durum == Durum.Bozuk) Koru(kalinti);
            string icerik = $"v2\n{url}\n{eskiBayrak}\n{eskiAdres}";
            if (Ayristir(icerik) != (url, eskiBayrak, eskiAdres))
                throw new IOException(Dil.Sec("Önceki proxy ayarı eksiksiz kaydedilemiyor. Windows ayarı değiştirilmedi.", "Could not save all previous proxy settings. Windows settings were not changed."));
            KorumaliYaz(Dosya, Baslik, Utf8.GetBytes(icerik), degistir: true);
            WinInet.Yaz(eskiBayrak | PacAcik, url);
            bizim = url;
            return true;
        }
    }

    // Kapanışta Windows ayarı okunamazsa veya yazılamazsa yedek bir sonraki açılışa kalır.
    // Kaldırıcı ise GeriAl hatasını görmeli ve işlemi durdurmalı.
    public static bool KapanistaGeriAl()
    {
        try { GeriAl(); return true; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void GeriAl()
    {
        lock (kilit)
        {
            if (bizim == null) return;
            var (bayrak, adres) = WinInet.Oku();
            if (adres == bizim) WinInet.Yaz(PacBirlestir(bayrak, eskiBayrak), eskiAdres); // başkası değiştirdiyse elleme
            bizim = null;
            Kayit.Yaz(Dosya, null);
        }
    }

    // PAC yalnızca önceden de açıksa ve kullanıcı bu arada kapatmadıysa açık kalsın. Windows, PAC kapatılınca adresi tutabiliyor.
    // Diğer bayraklar (elle girilen proxy, otomatik algılama) şimdiki gibi kalır.
    static int PacBirlestir(int simdiki, int onceki) => simdiki & (onceki | ~PacAcik);

    // Altıgeçit Lite açık değilken, düzgün kapanmamış bir çalışmadan kalan ayarı geri al (kaldırırken).
    // Geri alınamazsa hata verir; kaldırıcı o zaman durur ve yedeği silmez.
    public static void ArtigiTemizle()
    {
        string? adres = WinInet.Oku().Adres;
        bool kalinti = adres != null && Regex.IsMatch(adres, Desen);
        var (durum, kayit) = KayitOku(ayriSaklanabilir: !kalinti);
        if (adres == null || (!kalinti && !(durum == Durum.Gecerli && adres == kayit.Uygulanan)))
        {
            // Ayar silinmiş ya da başka bir programa geçmiş olabilir. Kaldırıcı birazdan ana kaydı silecek.
            if (durum == Durum.Bozuk) Koru(false);
            return;
        }
        if (!Ayarla(adres)) return;
        GeriAl();
    }

    // Okunamayan bir dosya hiçbir zaman "kayıt yok" sayılmaz.
    static (Durum, (string? Uygulanan, int Bayrak, string? Adres)) KayitOku(bool ayriSaklanabilir = false)
    {
        string? metin;
        try { metin = Kayit.OkuKesin(Dosya); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException(Dil.Sec("Önceki proxy ayarının yedeği okunamadı. Windows ayarı ve yedek korundu.", "Could not read the previous proxy backup. Windows settings and backup were preserved."), e);
        }
        if (metin == null) return (Durum.Yok, default);
        // Hesap veya profil geçici olarak kullanılamıyor olabilir. v3 hatasını eski bozuk kayıt gibi
        // yorumlamak gerçek ayarın yerine boş ayar yazılmasına yol açar.
        if (metin.StartsWith("v3", StringComparison.Ordinal))
        {
            try
            {
                byte[] veri = Ac(metin, Baslik);
                try
                {
                    string ic = Utf8.GetString(veri);
                    if (ic.StartsWith("v2\n", StringComparison.Ordinal) && Ayristir(ic) is { } sonuc)
                        return (Durum.Gecerli, sonuc);
                    throw new FormatException();
                }
                finally { CryptographicOperations.ZeroMemory(veri); }
            }
            catch (Exception e) when (e is CryptographicException or FormatException or DecoderFallbackException)
            {
                // Yalnızca kaldırmada, Windows artık Lite'ı göstermiyorsa özgün dosyayı ayrıca koru.
                if (ayriSaklanabilir) return (Durum.Bozuk, default);
                throw new IOException(Dil.Sec("Korumalı proxy yedeği açılamadı. Windows ayarı ve yedek değiştirilmedi. ", "Could not open the protected proxy backup. Windows settings and backup remain unchanged. ") +
                    Dil.Sec("Yedeği oluşturan Windows hesabıyla yeniden dene. Yedek dosyasını paylaşma.", "Try again with the Windows account that created the backup. Do not share the backup file."), e);
            }
        }
        return Ayristir(metin) is { } d ? (Durum.Gecerli, d) : (Durum.Bozuk, default);
    }

    static byte[] Ac(string metin, string baslik)
    {
        if (!metin.StartsWith(baslik, StringComparison.Ordinal) || metin.Length == baslik.Length)
            throw new FormatException();
        return ProtectedData.Unprotect(Convert.FromBase64String(metin[baslik.Length..]), null, DataProtectionScope.CurrentUser);
    }

    // Açık baytlar geçici dosyaya bile yazılmaz. Asıl kaydı değiştirmeden önce yazılanı
    // diskten yeniden oku, aynı hesapla aç ve özgün veriyle karşılaştır.
    static void KorumaliYaz(string ad, string baslik, byte[] veri, bool degistir)
    {
        string hedef = Kayit.Yol(ad), gecici = Kayit.Yol(Dosya) + ".tmp";
        bool olustu = false;
        try
        {
            byte[] sifreli = ProtectedData.Protect(veri, null, DataProtectionScope.CurrentUser);
            string metin = baslik + Convert.ToBase64String(sifreli);
            Directory.CreateDirectory(Kayit.Klasor);
            using (var d = new FileStream(gecici, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                olustu = true;
                d.Write(Utf8.GetBytes(metin));
                d.Flush(flushToDisk: true);
                d.Position = 0;
                using var oku = new StreamReader(d, Utf8, false, leaveOpen: true);
                byte[] kontrol = Ac(oku.ReadToEnd(), baslik);
                try
                {
                    if (!kontrol.AsSpan().SequenceEqual(veri)) throw new IOException(Dil.Sec("Yedek doğrulanamadı.", "Could not verify the backup."));
                }
                finally { CryptographicOperations.ZeroMemory(kontrol); }
            }
            File.Move(gecici, hedef, overwrite: degistir);
            olustu = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or FormatException or DecoderFallbackException)
        {
            throw new IOException(Dil.Sec("Proxy yedeği bu Windows hesabıyla korunup doğrulanamadı. Windows ayarı değiştirilmedi.", "Could not protect and verify the proxy backup with this Windows account. Windows settings were not changed."), e);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(veri);
            if (olustu)
            {
                try { File.Delete(gecici); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    // v2: "v2", uygulanan adres, önceki bayrak, önceki adres (boş olabilir; o zaman metin satır sonuyla biter).
    // En eski biçim: önceki bayrak, önceki adres. CRLF de kabul edilir; beklenen alanların ötesinde yalnızca boş satırlar olabilir.
    public static (string? Uygulanan, int Bayrak, string? Adres)? Ayristir(string metin)
    {
        string[] s = metin.Replace("\r\n", "\n").Split('\n').Select(x => x.TrimEnd('\r')).ToArray();
        int beklenen = s[0] == "v2" ? 4 : 2;
        if (s.Length > beklenen && s[beklenen..].All(x => x.Length == 0)) s = s[..beklenen];
        return s switch
        {
            ["v2", var uygulanan, var b, var a] when int.TryParse(b, out int bayrak) => (uygulanan, bayrak, a.Length > 0 ? a : null),
            [var b, var a] when b != "v2" && int.TryParse(b, out int bayrak) => (null, bayrak, a.Length > 0 ? a : null),
            _ => null, // bozuk
        };
    }

    // Kaydın kodlaması dahi bozuk olabilir. Metne çevirmeden özgün baytları sakla.
    static void Koru(bool kalinti)
    {
        string ad = BozukAdi();
        KorumaliYaz(ad, BozukBaslik, File.ReadAllBytes(Kayit.Yol(Dosya)), degistir: false);
        Bildirimler.Enqueue((kalinti ? Dil.Sec("Önceki proxy ayarı geri yüklenemedi. ", "Could not restore the previous proxy settings. ") : "") +
            string.Format(Dil.Sec("Okunamayan yedek Windows hesabınla korundu. Bu dosyayı paylaşma.\n{0}", "The unreadable backup was protected with your Windows account. Do not share this file.\n{0}"), Kayit.Yol(ad)));
    }
}
