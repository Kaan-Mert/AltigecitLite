"""Altıgeçit'i internete çıkmadan dener: istemci -> Altıgeçit -> sahte DPI -> TLS sunucusu, hepsi 127.0.0.1'de.
Kullanım: python yerel_test.py <AltigecitLite.exe>   (PATH'te openssl gerekir, geçici sertifika için)"""
from concurrent.futures import ThreadPoolExecutor
import hashlib, os, shutil, socket, ssl, struct, subprocess, sys, tempfile, threading, time, urllib.request

HOST, PORT = "www.engelli-site.test", 18881
VERI = os.urandom(5_000_000)


# Hiçbir bekleme sınırsız olmasın: takılan bir deneme bütün üretimi durdurmasın, nerede takıldığını söylesin.
socket.setdefaulttimeout(90)


def satir_oku(p, sure=60):
    """Uygulamanın yazdığı bir sonraki satır. Gelmezse uygulamanın ne beklediğini yazıp durur."""
    sonuc = []
    okuyan = threading.Thread(target=lambda: sonuc.append(p.stdout.readline()), daemon=True)
    okuyan.start(); okuyan.join(sure)
    if sonuc:
        return sonuc[0]
    durum = subprocess.run(["powershell", "-NoProfile", "-Command",
        f"$p = Get-Process -Id {p.pid}; 'pencere: [' + $p.MainWindowTitle + '], islemci: ' + $p.CPU; "
        "$p.Threads | Group-Object ThreadState, WaitReason | ForEach-Object { $_.Name + ': ' + $_.Count }; "
        "'WerFault: ' + @(Get-Process WerFault -ErrorAction SilentlyContinue).Count"],
        capture_output=True, text=True, timeout=60).stdout
    p.kill()
    raise RuntimeError(f"uygulama {sure} saniyede satır yazmadı (PID {p.pid}, çıkış {p.poll()})\n{durum}")


def dinle(isle):
    s = socket.create_server(("127.0.0.1", 0))
    s.settimeout(None)  # sunucu istemci beklerken süre işlemesin
    def dongu():
        while True:
            c, _ = s.accept()
            threading.Thread(target=isle, args=(c,), daemon=True).start()
    threading.Thread(target=dongu, daemon=True).start()
    return s.getsockname()[1]


def tls_sunucu(ctx):
    def isle(c):  # gelen veriyi özetle, özeti + aynı veriyi geri yolla
        try:
            with ctx.wrap_socket(c, server_side=True) as t:
                def tam_oku(n):
                    veri = bytearray()
                    while len(veri) < n:
                        parca = t.recv(min(65536, n - len(veri)))
                        if not parca:
                            raise ConnectionError("beklenmeyen EOF")
                        veri.extend(parca)
                    return bytes(veri)
                n = struct.unpack("!I", tam_oku(4))[0]
                veri = tam_oku(n)
                t.sendall(hashlib.sha256(veri).digest() + veri)
        except (OSError, struct.error):
            pass
    return dinle(isle)


def kayitlari_birlestir(b):
    govde = b""
    while len(b) >= 5:
        n = 5 + int.from_bytes(b[3:5], "big")
        govde, b = govde + b[5:n], b[n:]
    return govde


def sahte_dpi(tur, hedef, sayac):
    ad = b"engelli-site"
    def isle(c):
        sayac.append(1)
        u = socket.create_connection(("127.0.0.1", hedef))
        cevap_geldi = threading.Event()
        def geri():
            try:
                while d := u.recv(65536):
                    cevap_geldi.set()
                    c.sendall(d)
                c.shutdown(socket.SHUT_WR)
            except OSError:
                pass
        threading.Thread(target=geri, daemon=True).start()
        hepsi = b""
        try:
            while d := c.recv(65536):
                if not cevap_geldi.is_set():
                    hepsi += d
                    # TCP okuma sınırları değişebilir. Kararı TLS kayıtlarının birikmiş baytlarından ver.
                    birlesik = kayitlari_birlestir(hepsi)
                    if ((tur == "akis" and ad in hepsi)
                            or (tur == "tam" and ad in birlesik)
                            or (tur == "kayit" and ad in birlesik and ad not in hepsi)):
                        u.close()
                        if tur == "kayit":
                            time.sleep(20)
                        c.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack("hh", 1, 0))
                        c.close()  # RST
                        return
                u.sendall(d)
            u.shutdown(socket.SHUT_WR)
        except OSError:
            pass
    return dinle(isle)


def tunel_ac(hedef, timeout=30):
    s = socket.create_connection(("127.0.0.1", PORT), timeout=timeout)
    s.sendall(f"CONNECT {HOST}:{hedef} HTTP/1.1\r\n\r\n".encode())
    assert b" 200 " in s.recv(4096)
    return s


def istemci(ctx, hedef, proxy):
    s = tunel_ac(hedef) if proxy else socket.create_connection(("127.0.0.1", hedef), timeout=30)
    with ctx.wrap_socket(s, server_hostname=HOST) as t:  # sertifika doğrulaması açık
        t.sendall(struct.pack("!I", len(VERI)) + VERI)
        gelen = bytearray()
        while len(gelen) < 32 + len(VERI):
            d = t.recv(65536)
            if not d:
                break
            gelen += d
    return gelen == hashlib.sha256(VERI).digest() + VERI


def ac(exe, port, *ek):
    p = subprocess.Popen([exe, "--penceresiz", "--port", str(port), *ek], stdout=subprocess.PIPE, encoding="utf-8")
    satir_oku(p)
    return p


def baglan_cevabi(port, hedef):
    with socket.create_connection(("127.0.0.1", port), timeout=15) as s:
        s.sendall(f"CONNECT {hedef} HTTP/1.1\r\nHost: x\r\n\r\n".encode())
        return s.recv(4096).split(b" ")[1:2] == [b"403"]


def kapandi(s, sure):
    s.settimeout(sure)
    try:
        return s.recv(1) == b""
    except TimeoutError:
        return False
    except OSError:
        return True


def kural_testleri(exe, kontrol):
    g = ac(exe, PORT + 1)
    try:
        for hedef in ("example.com:443", "notdiscord.com:443", "discord.com.evil.test:443", "127.0.0.1:443", "192.168.1.1:443", "[::1]:443"):
            kontrol(f"liste dışı engelleniyor: {hedef}", baglan_cevabi(PORT + 1, hedef))
        for hedef in ("discord.com:25", "discord.com:80", "gateway.discord.gg:22"):
            kontrol(f"izinsiz port engelleniyor: {hedef}", baglan_cevabi(PORT + 1, hedef))
    finally:
        g.kill()
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as d:  # liste "*" olsa bile yerel ağ kapalı
        kopya = shutil.copy(exe, d)
        with open(os.path.join(d, "siteler-lite.txt"), "w") as s:
            s.write("*")
        g = ac(kopya, PORT + 2)
        try:
            for ip in ("127.0.0.1", "10.0.0.1", "192.168.1.1", "172.16.0.1", "172.31.255.1", "169.254.1.1", "100.64.0.1", "0.0.0.0", "198.18.0.1", "224.0.0.1", "[::1]"):
                kontrol(f"liste * iken yerel adres engelleniyor: {ip}", baglan_cevabi(PORT + 2, f"{ip}:443"))
        finally:
            g.kill(); g.wait()


def liste_testleri(exe, kontrol):  # adres nasıl yazılırsa yazılsın tanınsın; 25. port yasak olduğu için internete çıkmaz
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as d:
        kopya = shutil.copy(exe, d)
        with open(os.path.join(d, "siteler.txt"), "w") as eski:
            eski.write("*")
        g = ac(kopya, PORT + 3)
        try:
            baglan_cevabi(PORT + 3, "klasik.test:25")
            kontrol("Lite klasik liste dosyasını okumuyor", "listede yok" in satir_oku(g))
        finally:
            g.kill(); g.wait()
        for ad, icerik in (("boş", "# yorum"), ("bozuk", "gecersiz..test"), ("genişleyen", "*:443")):
            with open(os.path.join(d, "siteler-lite.txt"), "w", encoding="utf-8-sig") as s:
                s.write(icerik)
            p = subprocess.run([kopya, "--penceresiz", "--port", str(PORT + 3)],
                               capture_output=True, encoding="utf-8", timeout=10)
            kontrol(f"{ad} liste ile başlamıyor", p.returncode == 2 and "siteler-lite.txt" in p.stdout)
        with open(os.path.join(d, "siteler-lite.txt"), "w", encoding="utf-8-sig") as s:
            s.write("# not|https://www.Bir.test/sayfa?x=1|*.iki.test|uc.test:443|  dort.test  # not|www.bes.test/|yedi.test.|".replace("|", chr(10)))
        g = ac(kopya, PORT + 3)
        try:
            for ad in ("bir.test", "www.bir.test", "alt.iki.test", "uc.test", "dort.test", "bes.test", "yedi.test"):
                baglan_cevabi(PORT + 3, ad + ":25")
                kontrol(f"listede tanınıyor: {ad}", "portuna izin yok" in satir_oku(g))
            baglan_cevabi(PORT + 3, "alti.test:443")
            kontrol("listede olmayan tanınmıyor: alti.test", "listede yok" in satir_oku(g))
        finally:
            g.kill(); g.wait()


def client_hello(ctx):  # gerçek bir TLS istemcisinin ilk mesajı; sunucu adı HOST
    giden = ssl.MemoryBIO()
    t = ctx.wrap_bio(ssl.MemoryBIO(), giden, server_hostname=HOST)
    try:
        t.do_handshake()
    except ssl.SSLWantReadError:
        pass
    return giden.read()


def yarim_sunucu(sonra):  # ClientHello'yu alır, el sıkışmanın yalnızca başını yollar; sonra: "rst", "fin" ya da "bekle"
    def isle(c):
        try:
            c.recv(65536)
            c.sendall(bytes([22, 3, 3, 0, 64]) + bytes(20))  # 64 baytlık kaydın 20 baytı
            time.sleep(0.3)  # Altıgeçit cevabı alıp istemciye iletsin
            if sonra == "rst":
                c.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack("hh", 1, 0))
            elif sonra == "bekle":
                time.sleep(15)
            c.close()
        except OSError:
            pass
    return dinle(isle)


def sonuc_testleri(exe, kontrol, sunucu, ctx):
    """Bağlantı kurulamadan bitince Hatalar'a ne olduğu yazılıyor mu (1.4.2'ye kadar hiçbir şey yazılmıyordu)."""
    port = PORT + 4
    g = subprocess.Popen([exe, "--penceresiz", "--port", str(port), "--kuralsiz"], stdout=subprocess.PIPE, encoding="utf-8")
    satirlar = []
    threading.Thread(target=lambda: [satirlar.append(s) for s in g.stdout], daemon=True).start()
    def bekle(parca, sure=8):
        bitis = time.time() + sure
        while time.time() < bitis:
            if any(parca in s for s in satirlar):
                return True
            time.sleep(0.1)
        return False
    def tunel(hedef):
        s = socket.create_connection(("127.0.0.1", port), timeout=20)
        s.sendall(f"CONNECT {HOST}:{hedef} HTTP/1.1\r\n\r\n".encode())
        assert b" 200 " in s.recv(4096)
        return s
    def tam_baglanti():
        s = tunel(sunucu)
        with ctx.wrap_socket(s, server_hostname=HOST) as t:
            t.sendall(struct.pack("!I", 3) + b"abc")
            return t.recv(100)[32:] == b"abc"
    try:
        bekle("çalışıyor", 10)
        kontrol("tam bağlantı çalışıyor", tam_baglanti())
        kontrol("kayıtta bağlantıyı açan program ve TLS sürümü yazıyor", bekle("sunucu yanıt verdi (Kayit, TLS 1.3) · python"))
        for sonra, beklenen in (("rst", "TLS el sıkışması bitmeden sunucu tarafı bağlantıyı kesti"),
                                ("fin", "TLS el sıkışması bitmeden sunucu tarafı bağlantıyı kapattı")):
            with tunel(yarim_sunucu(sonra)) as s:
                s.sendall(client_hello(ctx))
                s.recv(4096)
                kontrol(f"sunucu el sıkışmada {'kesince' if sonra == 'rst' else 'kapatınca'} hemen Hatalar'a yazılıyor", bekle(beklenen, 3))
        with tunel(yarim_sunucu("bekle")) as s:
            s.sendall(client_hello(ctx))
            s.recv(4096)
            time.sleep(3.5)  # program sunucunun devamını bekleyip vazgeçiyor
        kontrol("sunucunun devamı gelmeyince Hatalar'a yazılıyor", bekle("sunucunun cevabının devamı gelmedi", 3))
        with tunel(sunucu) as s:
            s.sendall(client_hello(ctx))
            s.recv(4096)  # sunucunun cevabının başı geldi, program hemen vazgeçiyor (sertifikayı beğenmemiş gibi)
        kontrol("program el sıkışmayı uyarısız bırakınca Hatalar'a yazılıyor", bekle("program TLS el sıkışmasını uyarı göndermeden bıraktı", 3),
                "" if bekle("program TLS el sıkışmasını uyarı göndermeden bıraktı", 0.1) else "|".join(satirlar[-3:]).replace(chr(10), ""))
        once = len(satirlar)
        kontrol("sonra tam bağlantı yine çalışıyor", tam_baglanti())
        time.sleep(1)
        yeni = satirlar[once:]
        kontrol("tamamlanan bağlantı hata yazmıyor", not any("el sıkışma" in s or "bıraktı" in s for s in yeni), "".join(yeni).strip())
    finally:
        g.kill(); g.wait()


def tls_sonuc_testleri(exe, kontrol):
    """1.5.1: TLS'in tamamlanıp tamamlanmadığı ve kim bitirdiği. Her denemede ayrı site adı (dakikada bir sınırına takılmasın).
    Kural: tür 20 başarı değil; istemcinin şifreli kaydından sonra sunucudan şifreli kayıt geçerse TLS tamamlandı; tamamlanmadan
    görülen tür 21 program ya da sunucu uyarısı. Ölçülemeyen durum "Bilinmiyor"."""
    port = PORT + 5
    with tempfile.TemporaryDirectory() as d:
        k, s, s2 = os.path.join(d, "k.pem"), os.path.join(d, "s.pem"), os.path.join(d, "s2.pem")
        for cikti in (s, s2):
            subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-keyout", k if cikti == s else os.path.join(d, "k2.pem"),
                            "-out", cikti, "-subj", "/CN=t"], check=True, capture_output=True, env={**os.environ, "MSYS_NO_PATHCONV": "1"}, timeout=60)
        def sunucu_ctx(enfazla=None, egri=None, bilet=2):
            c = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); c.load_cert_chain(s, k); c.num_tickets = bilet
            if enfazla: c.maximum_version = enfazla
            if egri: c.set_ecdh_curve(egri)
            return c
        istemciler = {}
        for guvenilir in (True, False):  # dosyalar bu blok bitince siliniyor: bağlamlar şimdi hazırlanmalı
            istemciler[guvenilir] = ssl.create_default_context(cafile=s if guvenilir else s2)
            istemciler[guvenilir].check_hostname = False
        ctxler = {"13": sunucu_ctx(), "12": sunucu_ctx(ssl.TLSVersion.TLSv1_2), "hrr": sunucu_ctx(egri="secp384r1"), "bilet0": sunucu_ctx(bilet=0)}
        # 1.5.2: istemci sertifikası isteyen sunucu (program vermeyince TLS 1.3'te şifreli uyarıyla reddeder).
        ctxler["istemci_sert"] = sunucu_ctx()
        ctxler["istemci_sert"].verify_mode = ssl.CERT_REQUIRED
        ctxler["istemci_sert"].load_verify_locations(s)
    def tls_sunucusu(ctx, hemen_kapat=False):
        def isle(c):
            try:
                with ctx.wrap_socket(c, server_side=True) as t:
                    if hemen_kapat:  # el sıkışması bitti; bilet de veri de göndermeden, close_notify'sız kapat
                        return
                    veri = t.recv(100)
                    if veri: t.sendall(veri)
                    else: t.unwrap()
            except (OSError, ValueError):
                pass
        return dinle(isle)
    portlar = {ad: tls_sunucusu(c) for ad, c in ctxler.items()}
    portlar["biletsiz_kapat"] = tls_sunucusu(ctxler["bilet0"], hemen_kapat=True)
    g = subprocess.Popen([exe, "--penceresiz", "--port", str(port), "--kuralsiz"], stdout=subprocess.PIPE, encoding="utf-8")
    satirlar = []
    threading.Thread(target=lambda: [satirlar.append(x) for x in g.stdout], daemon=True).start()
    sayac = [0]
    def sonuc(ad, sure=6):
        bitis = time.time() + sure
        while time.time() < bitis:
            for x in satirlar:
                if f"  {ad}  sonuç: " in x:
                    return x.split("sonuç: ")[1].strip()
            time.sleep(0.05)
        return "yok"
    def dene(sunucu_adi, guvenilir, davranis):
        sayac[0] += 1
        ad = f"t{sayac[0]}.test"
        c = socket.create_connection(("127.0.0.1", port), timeout=10)
        c.sendall(f"CONNECT {ad}:{portlar[sunucu_adi]} HTTP/1.1\r\n\r\n".encode()); c.recv(4096)
        try:
            t = istemciler[guvenilir].wrap_socket(c, server_hostname=ad)
            if davranis == "veri":
                t.sendall(b"ok"); t.recv(100)
            elif davranis == "close_notify":
                t.unwrap()
            elif davranis == "bekle":  # sunucunun kapatmasını bekle
                t.recv(100)
            time.sleep(0.2)  # sunucunun oturum biletleri gelsin
            (t if davranis != "close_notify" else c).close()
        except (ssl.SSLError, OSError):
            c.close()
        return ad, sonuc(ad)
    try:
        time.sleep(1)
        for baslik, sunucu_adi, guvenilir, davranis, beklenen in (
                ("TLS 1.3 güvenilir, veri", "13", True, "veri", "Sorunsuz"),
                ("TLS 1.2 güvenilir, veri", "12", True, "veri", "Sorunsuz"),
                ("TLS 1.3 veri olmadan close_notify", "13", True, "close_notify", "Sorunsuz"),
                ("TLS 1.3 yalnızca oturum bileti", "13", True, "kapat", "Sorunsuz"),
                # Reddeden istemci uyarıdan hemen sonra RST ile kapatabiliyor; Windows okunmamış veriyi RST gelince atıyor.
                # O yüzden uyarı her seferinde görülemez. Beklenen: neden her seferinde program tarafında, hiçbiri sunucuda ya da sorunsuz.
                ("TLS 1.3 sertifika reddi", "13", False, "veri", "program"),
                ("TLS 1.2 sertifika reddi", "12", False, "veri", "program"),
                ("TLS 1.3 HelloRetryRequest ve sertifika reddi", "hrr", False, "veri", "program")):
            sonuclar = [dene(sunucu_adi, guvenilir, davranis)[1] for _ in range(6)]
            tamam = all(x in ("ProgramUyari", "ProgramBirakti") for x in sonuclar) if beklenen == "program" else sonuclar.count(beklenen) == 6
            kontrol(f"TLS sonucu: {baslik}: 6/6 {beklenen}", tamam, f"({', '.join(sonuclar)})")
        def satirlari(ad):
            return [x for x in satirlar if f"  {ad}  " in x and "sonuç: " not in x]
        for baslik, sunucu_adi, davranis, uygun in (
                ("TLS 1.3 biletsiz sunucu el sıkışmasından sonra kayıt göndermeden kapattı: belirsiz, 'bitmeden' denmiyor", "biletsiz_kapat", "bekle",
                 ("KapanisBelirsiz",)),
                # Sunucu şifreli uyarıyla reddedip RST gönderiyor: uyarı kaydı bazen tam görülüyor (iki yönde şifreli kayıt), bazen
                # RST'yle birlikte atılıyor (sunucu kesti). İkisinde de el sıkışmasının sonucu hakkında kesin bir şey denmemeli.
                ("TLS 1.3 sunucu istemci sertifikası istedi, program vermedi: 'bitmeden', 'veri aktarılırken' ve 'tamamlandı' denmiyor", "istemci_sert", "veri",
                 ("Sorunsuz", "SonradanKesildi", "KapanisBelirsiz", "SunucuKesti"))):
            denemeler = [dene(sunucu_adi, True, davranis) for _ in range(6)]
            time.sleep(0.3)
            iletiler = [x for ad, _ in denemeler for x in satirlari(ad)]
            yanlis = [x for x in iletiler if "bitmeden" in x or "veri aktarılırken" in x or "tamamlandı" in x]
            kontrol(f"TLS sonucu (1.5.2): {baslik}", all(x in uygun for _, x in denemeler) and not yanlis,
                    f"({', '.join(x for _, x in denemeler)}) {' '.join(yanlis)[:300]}")
        sonuclar = [dene("bilet0", True, "kapat")[1] for _ in range(6)]
        kontrol("TLS sonucu: biletsiz sunucu, program veri göndermeden kapattı: hata değil, bilinmiyor",
                all(x in ("Bilinmiyor", "Sorunsuz") for x in sonuclar), f"({', '.join(sonuclar)})")
        ad = f"eksik{sayac[0]}.test"
        c = socket.create_connection(("127.0.0.1", port), timeout=10)
        c.sendall(f"CONNECT {ad}:{portlar['13']} HTTP/1.1\r\n\r\n".encode()); c.recv(4096)
        c.sendall(bytes([22, 3, 1, 2, 0]) + b"yarim"); c.close()
        kontrol("TLS sonucu: eksik ilk mesaj ayrıca sayılıyor", sonuc(ad) == "EksikIlkMesaj")
        hatalar = [x for x in satirlar if "sorunsuz" in x.lower() and "el sıkışma" in x]
        kontrol("TLS sonucu: sorunsuz bağlantılar Hatalar'a satır yazmıyor", not hatalar, "".join(hatalar))
    finally:
        g.kill(); g.wait()


def yari_kapali_testi(exe, kontrol):
    """1.5.4: program isteğini yollayıp yalnızca yazma yönünü kapatıyor (FIN) ve cevabı bekliyor. Hepsi aynı anda çalışır."""
    port, r, satirlar = PORT + 8, {}, []
    with tempfile.TemporaryDirectory() as d:
        k, s = os.path.join(d, "k.pem"), os.path.join(d, "s.pem")
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-keyout", k, "-out", s, "-subj", "/CN=t"],
                       check=True, capture_output=True, env={**os.environ, "MSYS_NO_PATHCONV": "1"}, timeout=60)
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); ctx.load_cert_chain(s, k); ctx.num_tickets = 0
        ist = ssl.create_default_context(cafile=s); ist.check_hostname = False
    def sunucu(bekle):
        def isle(c):
            try:
                t = ctx.wrap_socket(c, server_side=True); t.recv(100); time.sleep(bekle); t.sendall(b"CEVAP"); time.sleep(0.3); t.close()
            except OSError:
                pass
        return dinle(isle)
    g = subprocess.Popen([exe, "--penceresiz", "--port", str(port), "--kuralsiz"], stdout=subprocess.PIPE, encoding="utf-8")
    threading.Thread(target=lambda: [satirlar.append(x) for x in g.stdout], daemon=True).start()
    def dene(ad, bekle):
        hedef = sunucu(bekle)
        c = socket.create_connection(("127.0.0.1", port), timeout=60)
        c.sendall(f"CONNECT {ad}:{hedef} HTTP/1.1\r\n\r\n".encode()); c.recv(4096)
        t = ist.wrap_socket(c, server_hostname=ad); t.sendall(b"istek"); time.sleep(0.2)
        socket.socket.shutdown(t, socket.SHUT_WR)
        try: veri = t.recv(100)
        except OSError: veri = b""
        time.sleep(0.3)
        r[ad] = (veri, [x.split("sonuç: ")[1].strip() for x in satirlar if f"  {ad}  sonuç: " in x])
    try:
        time.sleep(1)
        with ThreadPoolExecutor(max_workers=2) as havuz:
            isler = [havuz.submit(dene, *a) for a in (("yari1.test", 1), ("yari2.test", 33))]
            for is_ in isler:
                is_.result()
        kontrol("yarı kapalı (1.5.4): 1 sn sonra gelen cevap ulaşıyor ve sonuç bir kez, doğru yazılıyor", r["yari1.test"] == (b"CEVAP", ["Sorunsuz"]), str(r["yari1.test"]))
        kontrol("yarı kapalı (1.5.4): 30 sn'den geç gelen cevap da ulaşıyor", r["yari2.test"][0] == b"CEVAP" and len(r["yari2.test"][1]) == 1, str(r["yari2.test"]))
    finally:
        g.kill(); g.wait()


def port_testi(exe, kontrol):
    for p in ("70000", "-1", "0", "abc"):
        s = subprocess.run([exe, "--penceresiz", "--port", p], capture_output=True, encoding="utf-8", timeout=20)
        kontrol(f"--port {p} (1.5.4): çökmüyor, nedenini söyleyip kapanıyor", s.returncode == 2 and "65535" in s.stdout, f"({s.returncode})")


def hazir_testi(exe, kontrol):
    """1.5.2: --sistemsiz deneme kopyası Windows'un proxy ayarına ve Discord'a dokunmaz; kurulumun hazır sinyali pencerenin mesaj
    döngüsü çalışınca gelir. --simge: pencere gösterilmez (saatin yanında kısa süre bir simge görünür)."""
    import ctypes, uuid, winreg
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.CreateEventW.restype = ctypes.c_void_p
    k32.CreateEventW.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int, ctypes.c_wchar_p]
    k32.WaitForSingleObject.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
    k32.WaitForSingleObject.restype = ctypes.c_uint32
    k32.CloseHandle.argtypes = [ctypes.c_void_p]
    ad = "Local\\AltigecitLite-hazir-" + uuid.uuid4().hex
    olay = k32.CreateEventW(None, 1, 0, ad)

    def pac():
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Internet Settings") as a:
                return winreg.QueryValueEx(a, "AutoConfigURL")[0]
        except OSError:
            return None

    def discordlar():
        c = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Discord.exe", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout
        return sorted(x.split('","')[1] for x in c.splitlines() if x.startswith('"Discord.exe"'))

    once_pac, once_discord = pac(), discordlar()
    p = subprocess.Popen([exe, "--sistemsiz", "--simge", "--port", str(PORT + 7), "--hazir", ad])
    try:
        sonuc = k32.WaitForSingleObject(olay, 20000)
        kontrol("hazır sinyali (1.5.2): --sistemsiz kopya açılınca sinyal geliyor, kopya çalışmaya devam ediyor", sonuc == 0 and p.poll() is None, f"({sonuc})")
        time.sleep(2.5)  # Discord izleme zamanlayıcısı birkaç kez çalışsın
        kontrol("deneme kopyası (1.5.2): Windows'un proxy ayarına ve çalışan Discord'a dokunmadı",
                pac() == once_pac and discordlar() == once_discord and p.poll() is None, f"({len(once_discord)} Discord süreci)")
    finally:
        p.kill()
        p.wait()
        k32.CloseHandle(olay)


def sinir_testleri(kontrol, aktarim, sunucu, ctx):
    yarim = [socket.create_connection(("127.0.0.1", PORT)) for _ in range(50)]
    for s in yarim:
        s.sendall(b"CONNECT disc")  # başlığı bitirme
    tls = tunel_ac(sunucu)
    tls.sendall(b"\x16\x03\x01\x02\x00yarim")  # ilk TLS mesajını bitirme
    with tunel_ac(sunucu) as duz:
        duz.sendall(b"GET / HTTP/1.1")
        kontrol("TLS olmayan veri hemen kapatılıyor", kapandi(duz, 3))
    with tunel_ac(sunucu) as sahte:
        sahte.sendall(bytes([22, 3, 1, 0, 5]) + b"sahte")
        kontrol("TLS gibi başlayan sahte veri hemen kapatılıyor", kapandi(sahte, 3))

    dogrulama = ssl.MemoryBIO()
    istemci_tls = ctx.wrap_bio(ssl.MemoryBIO(), dogrulama, server_hostname="baska.test")
    try:
        istemci_tls.do_handshake()
    except ssl.SSLWantReadError:
        pass  # Sunucu yanıtını bekleyen TLS istemcisinin ilk mesajı bellekte hazır.
    with tunel_ac(sunucu) as uyusmayan:
        uyusmayan.sendall(dogrulama.read())
        kontrol("TLS sunucu adı CONNECT hedefiyle uyuşmayınca bağlantı kapanıyor", kapandi(uyusmayan, 3))

    t = time.time()
    kontrol("50 yarım istek varken normal bağlantı çalışıyor", aktarim())
    kontrol("yarım istekler süre dolunca kapanıyor", all(kapandi(s, 15) for s in yarim), f"({time.time() - t:.0f} sn)")
    kontrol("yarım TLS mesajı süre dolunca kapanıyor", kapandi(tls, 15), f"({time.time() - t:.0f} sn)")
    def baglan_israrla():  # çok hızlı açılınca Windows'un bekleme kuyruğu dolabiliyor; uygulamanın değil testin sorunu
        for deneme in range(20):
            try:
                return socket.create_connection(("127.0.0.1", PORT))
            except ConnectionRefusedError:
                time.sleep(0.05)
        raise ConnectionRefusedError("20 denemede bağlanılamadı")
    dolu = [baglan_israrla() for _ in range(512)]
    time.sleep(1)
    fazla = socket.create_connection(("127.0.0.1", PORT))
    kontrol("513. bağlantı hemen kapanıyor", kapandi(fazla, 3))
    kontrol("512 boş bağlantı süre dolunca kapanıyor", all(kapandi(s, 15) for s in dolu))
    kontrol("sonra normal bağlantı yine çalışıyor", aktarim())


def main():
    hata = 0
    def kontrol(ad, sonuc, ek=""):
        nonlocal hata
        hata += not sonuc
        print("GEÇTİ " if sonuc else "KALDI ", ad, "\t", ek, flush=True)

    with tempfile.TemporaryDirectory() as d:
        k, s = os.path.join(d, "k.pem"), os.path.join(d, "s.pem")
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-keyout", k, "-out", s,
                        "-subj", "/CN=test", "-addext", f"subjectAltName=DNS:{HOST}"], check=True, capture_output=True,
                       env={**os.environ, "MSYS_NO_PATHCONV": "1"}, timeout=60)
        sctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        sctx.load_cert_chain(s, k)
        cctx = ssl.create_default_context(cafile=s)

    sunucu = tls_sunucu(sctx)
    exe = os.path.abspath(sys.argv[1])
    gecit = ac(exe, PORT, "--kuralsiz")  # sahte DPI 127.0.0.1'de olduğu için
    with ThreadPoolExecutor(max_workers=1) as havuz:
        try:
            pac = urllib.request.build_opener(urllib.request.ProxyHandler({})).open(f"http://127.0.0.1:{PORT}/altigecit-lite.pac").read().decode()
            kontrol("PAC dosyası geliyor", "discord.com" in pac and f"PROXY 127.0.0.1:{PORT}; DIRECT" in pac)

            def pac_iste(host, yol="altigecit-lite.pac"):
                with socket.create_connection(("127.0.0.1", PORT), timeout=5) as s:
                    s.sendall(f"GET /{yol} HTTP/1.1|Host: {host}||".replace("|", chr(13) + chr(10)).encode())
                    return s.recv(4096).decode()
            kontrol("Lite klasik PAC yolunu sunmuyor", " 405 " in pac_iste(f"127.0.0.1:{PORT}", "altigecit.pac"))
            kontrol("PAC başka site adıyla istenince verilmiyor", all(" 403 " in pac_iste(h) for h in (f"kotu.test:{PORT}", f"127.0.0.1.kotu.test:{PORT}", "")))
            kontrol("PAC web sayfasına betik olarak katılamıyor", all(b in pac_iste(f"127.0.0.1:{PORT}") for b in ("X-Content-Type-Options: nosniff", "Cross-Origin-Resource-Policy: same-origin")))

            # Uzun bekleyen denemeler öbür testlerle aynı anda; sonuçları sonda yazılır.
            yari_sonuc = []
            yari = havuz.submit(yari_kapali_testi, exe, lambda *a: yari_sonuc.append(a))

            for tur in ("tam", "akis"):
                try:
                    istemci(cctx, sahte_dpi(tur, sunucu, []), proxy=False)
                    kontrol(f"kontrol: {tur} DPI'ı Altıgeçit'siz engelliyor", False)
                except OSError:
                    kontrol(f"kontrol: {tur} DPI'ı Altıgeçit'siz engelliyor", True)

            # "kayit" iki TLS kaydına bölünmüş ilk denemeyi sessizce düşürür. "acik" yalnız aktarımı sınar.
            # Yöntem hafızası host başına; hepsi 127.0.0.1 göründüğü için sıra önemli.
            for tur, deneme in (("akis", 1), ("kayit", 2), ("acik", 1)):
                sayac, t = [], time.time()
                try:
                    ok = istemci(cctx, sahte_dpi(tur, sunucu, sayac), proxy=True)
                except OSError as e:
                    ok = False; print("   ", e)
                bilgi = f"({len(sayac)} deneme, {time.time() - t:.1f} sn)"
                kontrol(f"{tur} bağlantısı, 5 MB iki yönde bozulmadan", ok, bilgi)
                kontrol(f"{tur} beklenen deneme sayısı {deneme}", len(sayac) == deneme, bilgi)

            sayac = []
            try:
                istemci(cctx, sahte_dpi("tam", sunucu, sayac), proxy=True); ok = False
            except OSError:
                ok = len(sayac) == 4
            kontrol("her şeyi birleştiren DPI: 4 yöntem denenip temiz kapanıyor", ok, f"({len(sayac)} deneme)")
            kontrol("Altıgeçit hâlâ ayakta", gecit.poll() is None and istemci(cctx, sunucu, proxy=True))
            sinir_testleri(kontrol, lambda: istemci(cctx, sunucu, proxy=True), sunucu, cctx)
            kural_testleri(exe, kontrol)
            liste_testleri(exe, kontrol)
            sonuc_testleri(exe, kontrol, sunucu, cctx)
            tls_sonuc_testleri(exe, kontrol)
            hazir_testi(exe, kontrol)
            port_testi(exe, kontrol)
            yari.result()
            if len(yari_sonuc) != 2:
                raise RuntimeError("Yarı kapalı bağlantı sonuçları eksik")
            for a in yari_sonuc: kontrol(*a)
        finally:
            gecit.kill()
            print("--- Altıgeçit çıktısı ---\n" + gecit.stdout.read())
    sys.exit(hata != 0)


main()
