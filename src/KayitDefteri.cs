// Kurulumun ve başlangıç ayarının kullandığı kayıt defteri işlemleri (yalnızca HKCU). Testler bellekte sahte bir defter verir:
// gerçek Windows kayıt defterine yazmazlar.

using Microsoft.Win32;

sealed record KayitDegeri(object Deger, RegistryValueKind Tur)
{
    // byte[] ve string[] içerikleriyle karşılaştırılır (record eşitliği dizilerde başvuruya bakar).
    public static bool Ayni(KayitDegeri? a, KayitDegeri? b) => a == null || b == null ? a == b : a.Tur == b.Tur && (a.Deger, b.Deger) switch
    {
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        (string[] x, string[] y) => x.SequenceEqual(y),
        var (x, y) => Equals(x, y),
    };
}

interface IKayitDefteri
{
    KayitDegeri? Oku(string anahtar, string ad);   // değer yoksa null
    string[]? Adlar(string anahtar);              // anahtar yoksa null
    void Yaz(string anahtar, string ad, KayitDegeri deger);
    void Sil(string anahtar, string ad);           // değer yoksa bir şey yapmaz
    void AnahtarSil(string anahtar);              // anahtar yoksa bir şey yapmaz
}

sealed class GercekKayitDefteri : IKayitDefteri
{
    public static readonly GercekKayitDefteri Ornek = new();

    public KayitDegeri? Oku(string anahtar, string ad)
    {
        using var k = Registry.CurrentUser.OpenSubKey(anahtar);
        return k?.GetValue(ad, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is object d ? new(d, k.GetValueKind(ad)) : null;
    }

    public string[]? Adlar(string anahtar)
    {
        using var k = Registry.CurrentUser.OpenSubKey(anahtar);
        return k?.GetValueNames();
    }

    public void Yaz(string anahtar, string ad, KayitDegeri deger)
    {
        using var k = Registry.CurrentUser.CreateSubKey(anahtar);
        k.SetValue(ad, deger.Deger, deger.Tur);
    }

    public void Sil(string anahtar, string ad)
    {
        using var k = Registry.CurrentUser.OpenSubKey(anahtar, writable: true);
        k?.DeleteValue(ad, throwOnMissingValue: false);
    }

    public void AnahtarSil(string anahtar) => Registry.CurrentUser.DeleteSubKeyTree(anahtar, throwOnMissingSubKey: false);
}
