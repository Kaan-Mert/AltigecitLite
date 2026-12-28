// Yalnızca uygulamaya derlenmiş iki metinden birini seçer.
// İş parçacığı kültürü, günlük ayrıştırması ve protokol değerleri değişmez.
static class Dil
{
    static volatile bool ingilizce;
    public static bool Ingilizce { get => ingilizce; set => ingilizce = value; }
    public static string Sec(string tr, string en) => Ingilizce ? en : tr;
    // Tanılamada saklanan son nedenler, gösterildikleri anda seçilen dilde okunur.
    // Yalnız sabit açıklamalar ve sınıflandırılmış hata kodları saklanır.
    internal readonly record struct Metin(string Tr, string En)
    {
        public override string ToString() => Sec(Tr, En);
    }

    public static string AlanSayisi(int adet) => Ingilizce ?
        (adet == 1 ? "1 domain" : $"{adet} domains") : $"{adet} alan adı";

    internal static bool Belirle(string? tercih, string windowsDili) => tercih switch
    {
        "tr" => false,
        "en" => true,
        _ => !string.Equals(windowsDili, "tr", StringComparison.OrdinalIgnoreCase)
    };
}
