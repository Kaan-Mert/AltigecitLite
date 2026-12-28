# Altıgeçit Lite'ın yeni sürümünü üretir: derler, yerel testleri çalıştırır, hepsi geçerse Uygulama\AltigecitLite.exe'yi değiştirir,
# paylaşım ZIP'ini hazırlar ve kaynak kodunu Arsiv\AltigecitLite-<sürüm>-kaynak.zip olarak saklar (eskileri silinmez). Uygulama\
# klasöründeki önceki paylaşım ZIP'i Arsiv\paylasim\'e taşınır (silinmez).
# SURUM.txt derleme ayrıntılarını, SHA256SUMS.txt dağıtım dosyalarının özetlerini içerir.
#
# Kaynak kimliği, dosyaların göreli yolları ve içeriklerinden hesaplanan SHA-256 özetinin ilk 12 hanesidir.
# Sürümden ayrı tutulur ve yerel Tanılama ayrıntılarında görünür. Aynı numarada farklı kaynak varsa betik, dağıtım
# dosyalarına dokunmadan durur: sürüm numarasını artırmak gerekir. Derleme, testler ve arşiv aynı geçici kopyadan yapılır.
# Kullanım: önce Altıgeçit Lite'ı kapat, sonra bu klasörde:  pwsh -File surum-uret.ps1
param([switch]$SadeceTest)
$ErrorActionPreference = 'Stop'
$kok = $PSScriptRoot
$gecici = [IO.Directory]::CreateTempSubdirectory('altigecit-').FullName
if (-not (Get-Command openssl -ErrorAction Ignore)) { $env:PATH += ';C:\Program Files\Git\mingw64\bin;C:\Program Files\Git\usr\bin' } # testin geçici sertifikası için
$env:PYTHONUTF8 = '1'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$kimlikDisi = 'SURUM.txt', 'KAYNAK-KIMLIGI.txt'

# Sıralı (yol, içerik) çiftlerinden kimlik. Yollar '/' ile, büyük-küçük harf korunarak, sıralama sıradan (ordinal).
function Kimlik($dosyalar) {
    $sirali = [System.Collections.Generic.List[object]]::new()
    foreach ($d in $dosyalar) { if ($kimlikDisi -notcontains $d.Yol) { $sirali.Add($d) } }
    $sirali.Sort([Comparison[object]] { param($a, $b) [string]::CompareOrdinal($a.Yol, $b.Yol) })
    $ms = [IO.MemoryStream]::new()
    foreach ($d in $sirali) {
        $ad = [Text.Encoding]::UTF8.GetBytes($d.Yol); $ms.Write($ad, 0, $ad.Length); $ms.WriteByte(0)
        $ms.Write($d.Icerik, 0, $d.Icerik.Length); $ms.WriteByte(0)
    }
    return ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($ms.ToArray()))).ToLowerInvariant().Substring(0, 12)
}

function ArsivKimligi([string] $zip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $dosyalar = foreach ($e in $z.Entries | Where-Object { $_.Name }) {
            $ms = [IO.MemoryStream]::new(); $s = $e.Open(); $s.CopyTo($ms); $s.Dispose()
            [pscustomobject]@{ Yol = $e.FullName.Replace('\', '/'); Icerik = $ms.ToArray() }
        }
        return Kimlik $dosyalar
    }
    finally { $z.Dispose() }
}

function Paketle([string]$dizin, [string]$hedefZip, [string[]]$adlar) {
    # Dosya zamanı, yerel saat dilimi ve dizin sırası ZIP özetini değiştirmesin.
    $zip = [IO.Compression.ZipFile]::Open($hedefZip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($ad in $adlar) {
            $girdi = $zip.CreateEntry($ad.Replace('\', '/'))
            $girdi.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $akim = $girdi.Open()
            try { $akim.Write([IO.File]::ReadAllBytes((Join-Path $dizin $ad))) }
            finally { $akim.Dispose() }
        }
    }
    finally { $zip.Dispose() }
}

try {
    Push-Location -LiteralPath $kok
    $sdk = (Get-Content -LiteralPath "$kok\global.json" -Raw | ConvertFrom-Json).sdk.version
    $kurulu = dotnet --version
    if ($LASTEXITCODE -ne 0 -or $kurulu -ne $sdk) { throw "Sürüm üretimi için .NET SDK $sdk gerekli." }
    # Açık dosya listesi. Kişisel test verileri ve yerel inceleme notları arşive alınmaz.
    $kaynak = @(
        'global.json'
        'Directory.Build.props'
        'paket-dogrula.ps1'
        'src/AltigecitLite.csproj'
        'src/Baslangic.cs'
        'src/Dil.cs'
        'src/Discord.cs'
        'src/DiscordKaydi.cs'
        'src/GuvenliDosya.cs'
        'src/Istatistik.cs'
        'src/Kayit.cs'
        'src/KayitDefteri.cs'
        'src/Kurulum.cs'
        'src/KurulumIslemi.cs'
        'src/Program.cs'
        'src/Manzara.cs'
        'src/Dugme.cs'
        'src/ListePenceresi.cs'
        'src/BaglantiYardimi.cs'
        'src/Cizimler/Gunduz.png'
        'src/Cizimler/Gece.png'
        'src/Cizimler/Aksam.png'
        'src/Proxy.cs'
        'src/SistemProxy.cs'
        'src/Siteler.cs'
        'src/Surec.cs'
        'src/Tani.cs'
        'src/WinInet.cs'
        'src/siteler-lite.txt'
        'src/altigecit.ico'
        'paylasim/NASIL-KULLANILIR.txt'
        'test/yerel_test.py'
        'test/senaryolar.tsv'
        'test/arayuz/Arayuz.csproj'
        'test/arayuz/Test.cs'
        'test/cekirdek/Cekirdek.csproj'
        'test/cekirdek/Test.cs'
        'test/discord/DiscordTest.csproj'
        'test/discord/Test.cs'
        'test/discord/sahte/Program.cs'
        'test/discord/sahte/SahteDiscord.csproj'
        'test/kurulum/Kurulum.csproj'
        'test/kurulum/Test.cs'
        'test/proxy-ayari/ProxyAyari.csproj'
        'test/proxy-ayari/Test.cs'
        '.github/workflows/windows.yml'
        '.github/dependabot.yml'
        '.github/ISSUE_TEMPLATE/config.yml'
        '.github/ISSUE_TEMPLATE/hata.yml'
        '.github/ISSUE_TEMPLATE/oneri.yml'
        '.github/PULL_REQUEST_TEMPLATE.md'
        '.gitattributes'
        '.gitignore'
        'README.md'
        'SECURITY.md'
        'docs/TEKNIK.md'
        'LICENSE'
        'README.en.md'
        'CONTRIBUTING.md'
        'CHANGELOG.md'
        'docs/YAYIN.md'
        'docs/demo.webp'
        'docs/demo-en.webp'
        'docs/indir.svg'
        'docs/download.svg'
        'surum-uret.ps1'
    )
    foreach ($f in Get-ChildItem "$kok\test" -Recurse -File | Where-Object FullName -NotMatch '\\(bin|obj|__pycache__)\\') {
        if ($kaynak -cnotcontains $f.FullName.Substring($kok.Length + 1).Replace('\', '/')) {
            Write-Warning 'test klasöründe liste dışı dosya var. Arşive alınmadı.'
        }
    }
    foreach ($d in $kaynak) {
        $hedef = Join-Path "$gecici\kaynak" $d
        New-Item -ItemType Directory -Force (Split-Path $hedef) | Out-Null
        $dosya = Get-Item -LiteralPath "$kok\$d" -Force
        if ($dosya.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Bağlantı kaynak olamaz: $d" }
        if ($d.EndsWith('.ico') -or $d.EndsWith('.png') -or $d.EndsWith('.webp')) {
            Copy-Item -LiteralPath $dosya.FullName $hedef
            (Get-Item -LiteralPath $hedef).LastWriteTime = Get-Date # eski tarihli geçici dosyayı Windows üretim sürerken silebiliyor
        }
        else {
            $metin = [IO.File]::ReadAllText($dosya.FullName, [Text.UTF8Encoding]::new($false, $true))
            [IO.File]::WriteAllText($hedef, $metin.ReplaceLineEndings("`n"))
        }
    }
    $kimlik = Kimlik ($kaynak | ForEach-Object { [pscustomobject]@{ Yol = $_.Replace('\', '/'); Icerik = [IO.File]::ReadAllBytes("$gecici\kaynak\$_") } })
    $proje = ([xml](Get-Content -LiteralPath "$gecici\kaynak\src\AltigecitLite.csproj" -Raw)).Project.PropertyGroup
    $surum = $proje.Version

    # 2) Aynı sürüm numarasıyla farklı kaynak arşivlenmiş mi? Dağıtım dosyalarına dokunmadan önce.
    $arsivYolu = "$kok\Arsiv\AltigecitLite-$surum-kaynak.zip"
    if (-not $SadeceTest -and (Test-Path -LiteralPath $arsivYolu)) {
        $eski = ArsivKimligi $arsivYolu
        if ($eski -ne $kimlik) { throw "Arsiv\AltigecitLite-$surum-kaynak.zip başka bir kaynakla (kimlik $eski) üretilmiş; bu kaynağın kimliği $kimlik. src\AltigecitLite.csproj'daki sürümü artır. Hiçbir dosya değiştirilmedi." }
        "Aynı kaynak daha önce de $surum olarak arşivlenmiş (kimlik $kimlik): yeniden üretiliyor."
    }

    # 3) Derleme ve testler, geçici kopyadan.
    dotnet publish "$gecici\kaynak\src\AltigecitLite.csproj" -c Release -o "$gecici\cikti" -nologo -v q "-p:LiteKaynakKimligi=$kimlik"
    if ($LASTEXITCODE) { throw 'Derleme başarısız.' }
    # Test projeleri sırayla derlenir, sonra takımlar aynı anda çalışır: hepsi ayrı port, klasör, kilit ve süreç adı kullanır.
    dotnet build "$gecici\kaynak\test\discord\sahte" -o "$gecici\sahte-discord" -nologo -v q
    if ($LASTEXITCODE) { throw 'Sahte Discord derlenemedi.' }
    foreach ($p in 'proxy-ayari', 'cekirdek', 'kurulum', 'discord', 'arayuz') {
        dotnet build "$gecici\kaynak\test\$p" -o "$gecici\testler\$p" -nologo -v q
        if ($LASTEXITCODE) { throw "Test projesi derlenemedi: $p" }
    }
    $takimlar = @(
        [pscustomobject]@{ Ad = 'yerel'; Komut = 'python'; Degisken = "$gecici\kaynak\test\yerel_test.py", "$gecici\cikti\AltigecitLite.exe" }
        # proxy-ayari: sahte Windows; cekirdek: sahte DNS; kurulum: sahte kayıt defteri ve teste özel kilitler
        foreach ($p in 'proxy-ayari', 'cekirdek', 'kurulum', 'arayuz') {
            $program = (Get-Item -Path "$gecici\testler\$p\*.exe").FullName
            [pscustomobject]@{ Ad = $p; Komut = $program; Degisken = @() }
        }
        # kurallar: her adımda her aksiliği çıkaran uzun denemeler, kısa testlerden ayrı çalışır
        foreach ($b in 0..2) { [pscustomobject]@{ Ad = "proxy-ayari kurallar $b"; Komut = (Get-Item -Path "$gecici\testler\proxy-ayari\*.exe").FullName; Degisken = 'kurallar', "$b" } }
        [pscustomobject]@{ Ad = 'kurulum kurallar'; Komut = "$gecici\testler\kurulum\Kurulum.exe"; Degisken = @('kurallar') }
        # discord: sahte süreçlerle, gerçek Discord'a dokunmaz; on iki bölümü birbirinden bağımsız (9-12: kurallar)
        foreach ($b in 1..12) { [pscustomobject]@{ Ad = "discord $b"; Komut = "$gecici\testler\discord\DiscordTest.exe"; Degisken = "$gecici\sahte-discord", "$b" } }
    )
    $sonuclar = $takimlar | ForEach-Object -ThrottleLimit 6 -Parallel {
        # Her takımın süresi sınırlı: takılan olursa öbürlerini bekletmez, adı ve son satırı yazılır.
        $t = $_; $sinir = 8
        $b = [Diagnostics.ProcessStartInfo]::new($t.Komut)
        $b.UseShellExecute = $false; $b.RedirectStandardOutput = $true; $b.StandardOutputEncoding = [Text.Encoding]::UTF8
        foreach ($d in $t.Degisken) { $b.ArgumentList.Add($d) }
        if ($t.Komut -eq 'python') { $b.Environment['PYTHONIOENCODING'] = 'utf-8' }
        $s = [Diagnostics.Process]::Start($b); $oku = $s.StandardOutput.ReadToEndAsync()
        $bitti = $s.WaitForExit($sinir * 60000)
        if (-not $bitti) { $s.Kill($true); $s.WaitForExit(10000) | Out-Null }
        $c = @(if ($oku.Wait(10000)) { $oku.Result -split "`r?`n" | Where-Object { $_ } })
        if (-not $bitti) { Write-Warning "Takım $($t.Ad) $sinir dakikada bitmedi. Son satır: $($c | Select-Object -Last 1)" }
        [pscustomobject]@{ Ad = $t.Ad; Kod = $(if ($bitti) { $s.ExitCode } else { -1 }); Cikti = $c }
    }
    if (@($sonuclar).Count -ne $takimlar.Count) { throw 'Bazı test takımları sonuç vermedi.' }
    $cikti = @($sonuclar | Sort-Object Ad | ForEach-Object Cikti)
    $kalanTakim = @($sonuclar | Where-Object { $_.Kod -ne 0 -or -not ($_.Cikti -match '^GEÇTİ') } | ForEach-Object Ad)
    # Kimlikler takım ve test başlığından oluşur. Değişken tanı metni sekmeden sonra gelir.
    $beklenen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($satir in Get-Content -LiteralPath "$gecici\kaynak\test\senaryolar.tsv" -Encoding utf8) {
        if (-not $beklenen.Add($satir)) { throw "Yinelenen test tanımı: $satir" }
    }
    foreach ($s in $sonuclar) {
        foreach ($satir in $s.Cikti -match '^(GEÇTİ|KALDI) ') {
            $ad = ($satir.Substring(6) -split "`t", 2)[0].Trim()
            if (-not $beklenen.Remove("$($s.Ad)`t$ad")) {
                Write-Warning "Yinelenen veya beklenmeyen test: $($s.Ad) / $ad"
                $kalanTakim += $s.Ad
            }
        }
    }
    if ($beklenen.Count) {
        $beklenen | ForEach-Object { Write-Warning "Eksik test: $_" }
        $kalanTakim += 'eksik sonuç'
    }
    $testKodu = $kalanTakim.Count
    $cikti | Where-Object { $_ -match '^(GEÇTİ|KALDI)' }
    $gecen = @($cikti -match '^GEÇTİ').Count; $kalan = @($cikti -match '^KALDI').Count
    foreach ($s in $sonuclar) { "Takım $($s.Ad) = $(@($s.Cikti -match '^GEÇTİ').Count)" }
    if ($testKodu -or $kalan -or -not $gecen) { throw "Testler geçmedi ($gecen geçti, $kalan kaldı; takım: $($kalanTakim -join ', ')). Uygulama değiştirilmedi." }
    $tamSurum = (Get-Item -LiteralPath "$gecici\cikti\AltigecitLite.exe").VersionInfo.ProductVersion
    if ($tamSurum -cne $surum) { throw "EXE'nin sürümü beklenen gibi değil ($tamSurum, beklenen $surum)." }

    $exe = "$gecici\cikti\AltigecitLite.exe"
    if ((Get-Item -LiteralPath $exe).Length -ge 1000000) { throw 'Lite EXE 1 MB sınırına ulaştı. Paket oluşturulmadı.' }
    if ($SadeceTest) { "Test sonucu $tamSurum, $gecen geçti, $kalan kaldı."; return }
    $paketAdi = "AltigecitLite-$surum-$($proje.RuntimeIdentifier).zip"
    $paylasim = New-Item -ItemType Directory "$gecici\paylasim"
    $icerik = 'AltigecitLite.exe','NASIL-KULLANILIR.txt','LICENSE'
    Copy-Item -LiteralPath "$gecici\kaynak\LICENSE" -Destination $paylasim.FullName
    Copy-Item -LiteralPath $exe -Destination $paylasim.FullName
    $not = (Get-Content -LiteralPath "$gecici\kaynak\paylasim\NASIL-KULLANILIR.txt" -Raw -Encoding utf8).TrimEnd() + "`n`n`nSürüm $tamSurum`nAltigecitLite.exe SHA-256: $((Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant())`n"
    [IO.File]::WriteAllText("$paylasim\NASIL-KULLANILIR.txt", ($not -replace "`r?`n", "`r`n"), [Text.UTF8Encoding]::new($true))
    Paketle $paylasim.FullName "$gecici\$paketAdi" $icerik

    @(
        "Altıgeçit Lite $tamSurum"
        "Kaynak kimliği: $kimlik (sıralı kaynak dosyalarının yolu ve içeriğinden)"
        "Üretim: $(Get-Date -Format 'yyyy-MM-dd HH:mm'), .NET SDK $(dotnet --version)"
        "Yerel testler: $gecen geçti, $kalan kaldı"
        ''
        'SHA-256'
        "$((Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant())  Uygulama\AltigecitLite.exe"
        "$((Get-FileHash -LiteralPath "$gecici\$paketAdi").Hash.ToLowerInvariant())  Uygulama\$paketAdi"
        foreach ($d in $kaynak) { "$((Get-FileHash -LiteralPath "$gecici\kaynak\$d").Hash.ToLowerInvariant())  $d" }
    ) | Set-Content "$gecici\SURUM.txt" -Encoding utf8
    Get-Content "$gecici\SURUM.txt" -Encoding utf8

    # Kaynak arşivi: derlenen ve test edilen geçici kopyanın kendisi, belgeler ve SURUM.txt. Sonradan "o sürümde ne vardı" diye bakılabilsin.
    # Testler geçici kopyada derleme artıkları (bin, obj) bıraktı: arşive yalnızca listedeki dosyalar girer.
    $arsiv = New-Item -ItemType Directory "$gecici\arsiv"
    foreach ($d in $kaynak) {
        $hedef = Join-Path $arsiv.FullName $d
        New-Item -ItemType Directory -Force (Split-Path $hedef) | Out-Null
        Copy-Item -LiteralPath "$gecici\kaynak\$d" $hedef
    }
    Copy-Item -LiteralPath "$gecici\SURUM.txt" "$arsiv\SURUM.txt"
    Set-Content -LiteralPath "$arsiv\KAYNAK-KIMLIGI.txt" -Value $kimlik -Encoding utf8
    New-Item -ItemType Directory -Force "$kok\Arsiv" | Out-Null
    $yeniArsiv = "$gecici\AltigecitLite-$surum-kaynak.zip"
    Paketle $arsiv.FullName $yeniArsiv ($kaynak + $kimlikDisi)
    if ((ArsivKimligi $yeniArsiv) -ne $kimlik) { throw 'Arşivin kimliği derlenen kaynağınkiyle aynı değil.' }
    $kontrol = "$gecici\dogrula"
    Expand-Archive -LiteralPath "$gecici\$paketAdi" -DestinationPath $kontrol
    if (@(Get-ChildItem -LiteralPath $kontrol -Force).Count -ne $icerik.Count) { throw 'Paket içeriği beklenmedik.' }
    foreach ($ad in $icerik) {
        if ((Get-FileHash -LiteralPath "$kontrol\$ad").Hash -ne (Get-FileHash -LiteralPath "$paylasim\$ad").Hash) { throw "Paket içeriği değişmiş: $ad" }
    }
    New-Item -ItemType Directory -Force "$kok\Uygulama" | Out-Null
    try { Copy-Item -LiteralPath $exe -Destination "$kok\Uygulama\AltigecitLite.exe" -Force } catch { throw "AltigecitLite.exe değiştirilemedi. Altıgeçit Lite açıksa kapatıp tekrar dene." }
    Copy-Item -LiteralPath "$gecici\$paketAdi" -Destination "$kok\Uygulama" -Force
    # Uygulama\ klasöründe yalnızca son paket kalsın; öncekiler Arsiv\paylasim\'e taşınır. Aynı adla farklı bir paket orada varsa
    # üzerine yazılmaz, adına zaman eklenir.
    New-Item -ItemType Directory -Force "$kok\Arsiv\paylasim" | Out-Null
    foreach ($eskiPaket in Get-ChildItem "$kok\Uygulama" -Filter 'AltigecitLite-*-win-x64.zip' | Where-Object Name -ne $paketAdi) {
        $hedefPaket = Join-Path "$kok\Arsiv\paylasim" $eskiPaket.Name
        if ((Test-Path -LiteralPath $hedefPaket) -and (Get-FileHash -LiteralPath $hedefPaket).Hash -eq (Get-FileHash -LiteralPath $eskiPaket.FullName).Hash) {
            Remove-Item -LiteralPath $eskiPaket.FullName # aynısı zaten arşivde
        }
        else {
            if (Test-Path -LiteralPath $hedefPaket) { $hedefPaket = Join-Path "$kok\Arsiv\paylasim" "$($eskiPaket.BaseName)-$(Get-Date -Format yyyyMMddHHmmss).zip" }
            Move-Item -LiteralPath $eskiPaket.FullName -Destination $hedefPaket
        }
    }

    Copy-Item -LiteralPath "$gecici\SURUM.txt" -Destination "$kok\SURUM.txt" -Force
    Copy-Item -LiteralPath $yeniArsiv $arsivYolu -Force # aynı kimlikteyse ya da yoksa (yukarıda denetlendi)
    @(
        foreach ($yol in "$kok\Uygulama\$paketAdi", $arsivYolu, "$kok\SURUM.txt") {
            "$((Get-FileHash -LiteralPath $yol -Algorithm SHA256).Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($yol))"
        }
    ) | Set-Content -LiteralPath "$kok\SHA256SUMS.txt" -Encoding utf8
    & "$kok\paket-dogrula.ps1" -Klasor $kok -Surum $surum -Proje
    "Kaynak arşivi: Arsiv\AltigecitLite-$surum-kaynak.zip (kimlik $kimlik)"
}
finally {
    Pop-Location
    $dizin = Get-Item -LiteralPath $gecici -ErrorAction SilentlyContinue
    if ($dizin.PSIsContainer -and $dizin.FullName -eq $gecici -and -not ($dizin.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $dizin.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
}
