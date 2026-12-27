# Os Windows do GitHub não têm placa de som. Instala o VB-CABLE, um cabo virtual: o que
# toca na saída "CABLE Input" chega na entrada "CABLE Output".
$ErrorActionPreference = 'Stop'
$pasta = "$env:RUNNER_TEMP\vbcable"
Invoke-WebRequest https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip -OutFile "$pasta.zip"
Expand-Archive "$pasta.zip" $pasta
# Confia no fabricante antes, senão o Windows abre uma janela perguntando.
$cat = Get-AuthenticodeSignature "$pasta\vbaudio_cable64_win7.cat"
$loja = [System.Security.Cryptography.X509Certificates.X509Store]::new('TrustedPublisher', 'LocalMachine')
$loja.Open('ReadWrite'); $loja.Add($cat.SignerCertificate); $loja.Close()
Start-Process "$pasta\VBCABLE_Setup_x64.exe" -ArgumentList '-i', '-h' -Wait

Set-Service Audiosrv -StartupType Automatic
Start-Service AudioEndpointBuilder, Audiosrv
# Programas de área de trabalho podem usar o microfone.
$chave = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
foreach ($c in $chave, "$chave\NonPackaged", $chave.Replace('HKLM', 'HKCU'), "$($chave.Replace('HKLM', 'HKCU'))\NonPackaged") {
    New-Item $c -Force | Out-Null
    Set-ItemProperty $c Value Allow
}
Start-Sleep 5
Get-CimInstance Win32_SoundDevice | Format-Table Name, Status
python -c "import sounddevice as s; print(s.query_devices())"
