// Windows'un otomatik proxy (PAC) ayarını okuyup yazan çağrılar. Testler bu dosyanın yerine sahtesini koyar.
// Kayıt defterine elle yazılmaz: Windows asıl kopyayı WinINET'te tutar ve elle silinen adresi geri getirir.

using System.ComponentModel;
using System.Runtime.InteropServices;

static class WinInet
{
    [StructLayout(LayoutKind.Sequential)]
    struct Secenek { public int Tur; public nint Deger; }

    [StructLayout(LayoutKind.Sequential)]
    struct Liste { public int Boy; public nint Baglanti; public int Adet, Hata; public nint Secenekler; }

    const int BaglantiSecenegi = 75, Bayraklar = 1, PacAdresi = 4, BayraklarArayuz = 10;

    public static (int Bayrak, string? Adres) Oku()
    {
        Secenek[] s = [new() { Tur = BayraklarArayuz }, new() { Tur = PacAdresi }];
        Cagir(s, (ref Liste l) => { int boy = l.Boy; return InternetQueryOption(0, BaglantiSecenegi, ref l, ref boy); });
        string? adres = Marshal.PtrToStringUni(s[1].Deger);
        Marshal.FreeHGlobal(s[1].Deger);
        return ((int)s[0].Deger, string.IsNullOrEmpty(adres) ? null : adres);
    }

    public static void Yaz(int bayrak, string? adres)
    {
        nint metin = Marshal.StringToHGlobalUni(adres ?? "");
        try
        {
            Cagir([new() { Tur = Bayraklar, Deger = bayrak }, new() { Tur = PacAdresi, Deger = metin }],
                (ref Liste l) => InternetSetOption(0, BaglantiSecenegi, ref l, l.Boy));
        }
        finally { Marshal.FreeHGlobal(metin); }
        InternetSetOption(0, 39, 0, 0); // açık programlar ayarı yeniden okusun
        InternetSetOption(0, 37, 0, 0);
    }

    delegate bool Cagri(ref Liste l);

    static void Cagir(Secenek[] secenekler, Cagri cagri)
    {
        var sabit = GCHandle.Alloc(secenekler, GCHandleType.Pinned);
        try
        {
            var l = new Liste { Boy = Marshal.SizeOf<Liste>(), Adet = secenekler.Length, Secenekler = sabit.AddrOfPinnedObject() };
            if (!cagri(ref l)) throw new Win32Exception();
        }
        finally { sabit.Free(); }
    }

    [DllImport("wininet.dll", EntryPoint = "InternetQueryOptionW", SetLastError = true)]
    static extern bool InternetQueryOption(nint oturum, int secenek, ref Liste liste, ref int boy);

    [DllImport("wininet.dll", EntryPoint = "InternetSetOptionW", SetLastError = true)]
    static extern bool InternetSetOption(nint oturum, int secenek, ref Liste liste, int boy);

    [DllImport("wininet.dll", EntryPoint = "InternetSetOptionW")]
    static extern bool InternetSetOption(nint oturum, int secenek, nint tampon, int boy);
}
