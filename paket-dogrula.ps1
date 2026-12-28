# Dört yayın dosyasını çalıştırmadan denetler. Dosyaların yayıncı kimliğini kanıtlamaz.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Klasor,
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Surum,
    [switch]$Proje
)
$ErrorActionPreference = 'Stop'
$kok = (Get-Item -LiteralPath $Klasor).FullName
$paket = "AltigecitLite-$Surum-win-x64.zip"
$kaynak = "AltigecitLite-$Surum-kaynak.zip"
$yollar = @{
    $paket = Join-Path $kok $(if ($Proje) { "Uygulama\$paket" } else { $paket })
    $kaynak = Join-Path $kok $(if ($Proje) { "Arsiv\$kaynak" } else { $kaynak })
    'SURUM.txt' = Join-Path $kok 'SURUM.txt'
}
$beklenen = @($yollar.Keys)
foreach ($satir in Get-Content -LiteralPath (Join-Path $kok 'SHA256SUMS.txt')) {
    if ($satir -cnotmatch '^([0-9a-f]{64})  (.+)$') { throw 'Özet biçimi hatalı.' }
    $ad = $Matches[2]
    if ($beklenen -cnotcontains $ad) { throw "Beklenmeyen veya yinelenen dosya $ad" }
    if ((Get-FileHash -LiteralPath $yollar[$ad] -Algorithm SHA256).Hash -ne $Matches[1]) { throw "Özet uyuşmadı $ad" }
    $beklenen = @($beklenen -cne $ad)
}
if ($beklenen.Count) { throw "Eksik özet $beklenen" }
$bilgi = Get-Content -LiteralPath $yollar['SURUM.txt']
if ($bilgi[1] -cnotmatch '^Kaynak kimliği: ([a-f0-9]{12}) ') { throw 'Kaynak kimliği eksik.' }
$kimlik = $Matches[1]
# 1.6.1 ve önceki paketlerde kimlik sürümün sonunda da bulunuyordu.
$eskiBicim = [version]$Surum -lt [version]'1.6.2'
$beklenenBaslik = if ($eskiBicim) { "Altıgeçit Lite $Surum+$kimlik" } else { "Altıgeçit Lite $Surum" }
if ($bilgi[0] -cne $beklenenBaslik) { throw 'Sürüm uyuşmadı.' }
function Get-GirdiOzeti($zip, [string]$ad) {
    $girdi = $zip.GetEntry($ad)
    if (!$girdi) { throw "ZIP içinde eksik dosya $ad" }
    $akis = $girdi.Open()
    try { return (Get-FileHash -InputStream $akis -Algorithm SHA256).Hash.ToLowerInvariant() }
    finally { $akis.Dispose() }
}
$win = [IO.Compression.ZipFile]::OpenRead($yollar[$paket])
try {
    if ($win.Entries.Count -ne 3 -or !$win.GetEntry('NASIL-KULLANILIR.txt')) { throw 'Paylaşım ZIP içeriği hatalı.' }
    $exe = Get-GirdiOzeti $win 'AltigecitLite.exe'
    $lisans = Get-GirdiOzeti $win 'LICENSE'
    $paketHash = (Get-FileHash -LiteralPath $yollar[$paket]).Hash.ToLowerInvariant()
    if ($bilgi -cnotcontains "$exe  Uygulama\AltigecitLite.exe" -or $bilgi -cnotcontains "$paketHash  Uygulama\$paket") {
        throw 'EXE veya paket sürüm kaydıyla uyuşmadı.'
    }
}
finally { $win.Dispose() }
$src = [IO.Compression.ZipFile]::OpenRead($yollar[$kaynak])
try {
    if (!$eskiBicim) {
        $kayit = $src.GetEntry('KAYNAK-KIMLIGI.txt')
        if (!$kayit -or $kayit.Length -gt 64) { throw 'Kaynak kimliği dosyası eksik veya geçersiz.' }
        $okuyucu = [IO.StreamReader]::new($kayit.Open())
        try { if ($okuyucu.ReadToEnd().Trim() -cne $kimlik) { throw 'Kaynak kimliği uyuşmadı.' } }
        finally { $okuyucu.Dispose() }
    }
    if ((Get-GirdiOzeti $src 'SURUM.txt') -ne (Get-FileHash -LiteralPath $yollar['SURUM.txt']).Hash -or
        (Get-GirdiOzeti $src 'LICENSE') -ne $lisans) { throw 'Kaynak ve uygulama aynı sürüme ait değil.' }
}
finally { $src.Dispose() }
"$($bilgi[0]) için iki ZIP, sürüm bilgisi, lisans ve EXE doğrulandı."
