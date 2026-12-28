using System.Diagnostics;

// Bu kontroller yalnızca pencere için. Süreç bilgisi kayda veya paylaşım özetine girmez.
enum Yonlendirme { Etkin, Degisti, Okunamadi, Deneme }

static class BaglantiYardimi
{
    public static Yonlendirme Durum(int port, bool sistemsiz)
    {
        if (sistemsiz) return Yonlendirme.Deneme;
        try
        {
            var (bayrak, adres) = WinInet.Oku();
            return (bayrak & 4) != 0 && adres == SistemProxy.Adres(port)
                ? Yonlendirme.Etkin : Yonlendirme.Degisti;
        }
        catch (System.ComponentModel.Win32Exception) { return Yonlendirme.Okunamadi; }
    }

    public static string Acikla(Yonlendirme durum) => durum switch
    {
        Yonlendirme.Etkin => Dil.Sec("Windows, Lite'ın proxy betiğini kullanıyor. Bu, her bağlantının başarılı olduğu anlamına gelmez.", "Windows is using Lite’s proxy script. Individual connections may still fail."),
        Yonlendirme.Degisti => Dil.Sec("Windows'un otomatik proxy ayarı değişmiş. Lite yerel olarak açık ama tarayıcın onu kullanmıyor olabilir. Başka bir proxy veya VPN ayarını kontrol et.", "Windows automatic proxy settings changed. Lite is still running, but your browser may no longer use it. Check other proxies or VPNs."),
        Yonlendirme.Deneme => Dil.Sec("Deneme modunda Windows yönlendirmesi ve Discord denetimi kapalı.", "Windows routing and Discord monitoring are off in test mode."),
        _ => Dil.Sec("Windows'un proxy ayarı şu anda okunamadı. Yönlendirmeyi doğrulamak için Ayrıntılar > Tanılama'yı yenile.", "Could not read Windows proxy settings. Refresh Details > Diagnostics to check routing.")
    };

    // Yalnızca kullanıcı yardım istediğinde tam süreç adıyla bak. Kurulum ya da sürücü taraması yapma.
    public static bool? GoodbyeCalisiyor()
    {
        try
        {
            var liste = Process.GetProcessesByName("goodbyedpi");
            foreach (var p in liste) p.Dispose();
            return liste.Length > 0;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception
            or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    public static string Metin(Yonlendirme durum, bool? calisiyor) =>
        Acikla(durum) + "\n\n" + (calisiyor switch
        {
            true => Dil.Sec("goodbyedpi.exe çalışıyor. Bu tek başına bir çakışma kanıtı değildir.", "goodbyedpi.exe is running. This alone does not prove a conflict."),
            false => Dil.Sec("Şu an goodbyedpi.exe görünmüyor. Farklı adla çalışan araçlar veya hizmetler bu kontrolde görünmeyebilir.", "goodbyedpi.exe was not found. Tools running under another name or as services may go undetected."),
            _ => Dil.Sec("GoodbyeDPI'ın çalışıp çalışmadığı denetlenemedi.", "Could not check whether GoodbyeDPI is running.")
        }) +
        Dil.Sec("\n\nGoodbyeDPI'ın yalnızca kurulu olması sorun olduğu anlamına gelmez. Kaldırman gerekmez.", "\n\nHaving GoodbyeDPI installed is fine. You do not need to uninstall it.") +
        Dil.Sec("\n\n1. Kendi açtığın başka bir ağ aracı varsa ve bağlantını kesmek güvenliyse onu kendi menüsünden geçici olarak durdur. Kurumsal VPN ve güvenlik yazılımlarına dokunma.", "\n\n1. If you started another network tool and can safely disconnect it, pause it from its own menu. Leave corporate VPNs and security software alone.") +
        Dil.Sec("\n\n2. Aynı siteyi yeniden dene. Sonuç değişmiyorsa aracı önceki durumuna getir. Hedefin Lite'ın site listesinde olduğunu kontrol et.", "\n\n2. Try the same site again. If nothing changes, restore the other tool to its previous state. Check that the target is on Lite’s site list.") +
        Dil.Sec("\n\n3. Sorun sürüyorsa Ayrıntılar'ı aç, Hatalar'a bak. Tanılama'da Yenile'yi seç. Paylaşmak istersen Panoya kopyala ile aldığın özeti önce gözden geçir.", "\n\n3. If the issue persists, open Details and check Errors. Select Refresh in Diagnostics. Review the summary from Copy to clipboard before sharing it.");
}
