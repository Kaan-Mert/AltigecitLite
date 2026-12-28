// SAHTE_MOD: kal (açık kal), erken (hemen kapan), devret (kendini yeniden başlat, ortamı koruyarak),
// devret-temiz (ayarı almamış bir kopyaya devret, Altıgeçit'in değişkenleri olmadan), cocuk (bir alt süreç açıp açık kal),
// hazir (SAHTE_OLAY adlı sinyali işaretleyip açık kal; kurulum testi), cik2 / cik3 (o çıkış koduyla kapan),
// baglan (127.0.0.1:SAHTE_PORT'a bağlanıp açık kal; bağlantıyı açan programın adı testi), udp (sesli görüşmedeki gibi bir UDP soketi
// açıp açık kal), udp-kisa (açılışta kısa süre UDP soketi açıp kapatır, sonra açık kalır; görüşme yok), baslatici / baslatici-ara (asıl Discord'u açıp kapanan başlatıcı). Ortamını ortam-PID.txt'ye yazar.
using System.Diagnostics;

string mod = Environment.GetEnvironmentVariable("SAHTE_MOD") ?? "kal";
File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, $"ortam-{Environment.ProcessId}.txt"),
    new[] { "ALL_PROXY", "HTTPS_PROXY", "NO_PROXY", "REQUEST_METHOD" }.Select(a => $"{a}={Environment.GetEnvironmentVariable(a) ?? "<yok>"}"));
if (mod is "cik2" or "cik3") return mod == "cik2" ? 2 : 3;
if (mod is "baslatici" or "baslatici-ara")
{
    // Gerçek başlatıcı gibi: Discord klasörünün kökünden açılır, biraz sonra asıl Discord'u (SAHTE_HEDEF) açar ve kapanır.
    // "-ara": arada adı Discord olmayan bir süreç daha var (SAHTE_ARA).
    Thread.Sleep(700);
    var b = new ProcessStartInfo(Environment.GetEnvironmentVariable(mod == "baslatici" ? "SAHTE_HEDEF" : "SAHTE_ARA")!) { UseShellExecute = false };
    b.Environment["SAHTE_MOD"] = mod == "baslatici" ? "kal" : "baslatici";
    Process.Start(b)!.Dispose();
    return 0;
}
if (mod == "udp")
{
    using var ses = new System.Net.Sockets.UdpClient(0);
    Thread.Sleep(Timeout.Infinite);
}
if (mod == "udp-kisa")
{
    // Gerçek Discord'un ağ süreci görüşme olmadan da açılışta kısa ömürlü UDP soketleri açıyor.
    using (new System.Net.Sockets.UdpClient(0)) Thread.Sleep(1500);
    Thread.Sleep(Timeout.Infinite);
}
if (mod == "baglan")
{
    using var c = new System.Net.Sockets.TcpClient();
    c.Connect("127.0.0.1", int.Parse(Environment.GetEnvironmentVariable("SAHTE_PORT")!));
    Thread.Sleep(Timeout.Infinite);
}
if (mod == "hazir")
{
    using var olay = EventWaitHandle.OpenExisting(Environment.GetEnvironmentVariable("SAHTE_OLAY")!);
    olay.Set();
    Thread.Sleep(Timeout.Infinite);
}
if (mod is "devret" or "devret-temiz" or "cocuk")
{
    var b = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
    b.Environment["SAHTE_MOD"] = "kal";
    if (mod == "devret-temiz") { b.Environment.Remove("ALL_PROXY"); b.Environment.Remove("HTTPS_PROXY"); }
    Process.Start(b)!.Dispose();
}
if (mod is "kal" or "cocuk") Thread.Sleep(Timeout.Infinite);
return 0;
