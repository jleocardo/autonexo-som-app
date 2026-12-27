# Instala o Autonexo Som sem reiniciar o Windows, mexe na tela do app como uma pessoa faria
# e confere, pelo som gravado, que ele age. No fim desinstala e confere que tudo voltou.
param([Parameter(Mandatory)] [string] $Instalador)
$ErrorActionPreference = 'Stop'
$aqui = $PSScriptRoot
$pasta = 'C:\Program Files\Autonexo Som'
$motor = "$pasta\motor\AutonexoMotor.exe"
$ajuste = "$pasta\motor\config\autonexo-som.txt"
$resultado = "$env:RUNNER_TEMP\resultado"
New-Item $resultado -ItemType Directory -Force | Out-Null
$falhas = 0

function Medir($wav, $nome) {
    $linha = python "$aqui\medir.py" "$aqui\$wav" "$resultado\$nome.wav"
    if ($LASTEXITCODE) { throw "medir.py: $linha" }
    Write-Host "$nome`: $linha"
    $valores = @{}
    foreach ($par in $linha.Split(' ')) { $k, $v = $par.Split('='); $valores[$k] = [double]$v }
    $valores
}
function Conferir($nome, $ok) {
    if ($ok) { Write-Host "PASSOU: $nome" } else { Write-Host "::error::FALHOU: $nome"; $script:falhas++ }
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$auto = [System.Windows.Automation.AutomationElement]
function Achar($nome, $tipo) {
    $condicao = [System.Windows.Automation.PropertyCondition]::new($auto::NameProperty, $nome)
    if ($tipo) {
        # O rótulo de texto ao lado da barra tem o mesmo nome dela.
        $condicao = [System.Windows.Automation.AndCondition]::new($condicao,
            [System.Windows.Automation.PropertyCondition]::new($auto::ControlTypeProperty, $tipo))
    }
    for ($i = 0; $i -lt 40; $i++) {
        $janela = $auto::RootElement.FindFirst('Children',
            [System.Windows.Automation.PropertyCondition]::new($auto::NameProperty, 'Autonexo Som'))
        if ($janela) {
            if ($nome -eq 'Autonexo Som') { return $janela }
            $achado = $janela.FindFirst('Descendants', $condicao)
            if ($achado) { return $achado }
        }
        Start-Sleep -Milliseconds 250
    }
    throw "Não achei '$nome' na tela"
}
function Escolher($nome) { (Achar $nome).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Clicar($nome) {
    # Clique de verdade: Select() não dispara o Click dos botões de modo.
    $r = (Achar $nome).Current.BoundingRectangle
    Add-Type -Namespace W -Name M -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e);'
    [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new($r.X + $r.Width / 2, $r.Y + $r.Height / 2)
    [W.M]::mouse_event(2, 0, 0, 0, 0); [W.M]::mouse_event(4, 0, 0, 0, 0)
    Start-Sleep -Milliseconds 400
}
function Ajustar($nome, $valor) {
    (Achar $nome ([System.Windows.Automation.ControlType]::Slider)).GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($valor)
}
function Fotografar($nome) {
    Start-Sleep -Milliseconds 600
    $r = (Achar 'Autonexo Som').Current.BoundingRectangle
    $foto = [System.Drawing.Bitmap]::new([int]$r.Width, [int]$r.Height)
    [System.Drawing.Graphics]::FromImage($foto).CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $foto.Size)
    $foto.Save("$resultado\tela-$nome.png")
}

$antes = Medir tom.wav antes
$vozAntes = Medir voz-com-ruido.wav voz-antes

# ---- Instalar ----
$cronometro = [Diagnostics.Stopwatch]::StartNew()
$codigo = (Start-Process $Instalador /S -Wait -PassThru).ExitCode
Write-Host "Instalador: código $codigo em $([int]$cronometro.Elapsed.TotalSeconds) s"
Conferir 'instalou sem reiniciar' ($codigo -eq 0)
& $motor estado
Set-ItemProperty HKLM:\SOFTWARE\EqualizerAPO EnableTrace 'true'
$semAjuste = Medir tom.wav sem-ajuste
Conferir 'antes de abrir o app o som não muda' ([math]::Abs($semAjuste.alto - $antes.alto) -lt 0.5)

try {
    # ---- App ----
    Start-Process "$pasta\AutonexoSom.exe"
    Achar 'Autonexo Som' | Out-Null
    Start-Sleep 2
    Fotografar som
    Clicar 'Manual'
    Ajustar 'Volume extra' 12
    Start-Sleep 3
    Get-Content $ajuste
    $alto = Medir tom.wav volume-12
    Conferir 'volume extra de 12 dB' ([math]::Abs($alto.alto - $antes.alto - 12) -lt 1)

    Ajustar 'Volume extra' 18
    Start-Sleep 3
    $maximo = Medir tom.wav volume-18
    Conferir 'no máximo, não passa do teto' ($maximo.pico -lt -0.5 -and $maximo.alto -gt $alto.alto + 3)

    foreach ($modo in 'Música', 'Filme', 'Voz', 'Jogo', 'Noite') { Clicar $modo }
    Fotografar som-noite
    Escolher 'Microfone'
    foreach ($modo in 'Leve', 'Forte') {
        # O tom e o reforço do PC também passam pelo cabo; desliga para medir só o microfone.
        Clicar $modo
        $texto = Get-Content $ajuste -Raw
        Set-Content $ajuste ($texto -replace '(?s)Stage: post-mix.*?(?=Stage: capture)', '') -NoNewline
        Start-Sleep 4
        $limpo = Medir voz-com-ruido.wav "voz-$modo"
        Conferir "ruído cai nas pausas ($modo)" ($limpo.baixo -lt $vozAntes.baixo - 15)
        Conferir "voz continua ($modo)" ($limpo.alto -gt $vozAntes.alto - 5)
    }
    $chave = Achar 'Ouvir meu microfone' ([System.Windows.Automation.ControlType]::CheckBox)
    $chave = $chave.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    Clicar 'Ouvir meu microfone'
    Start-Sleep 2
    Conferir 'ouvir o próprio microfone liga' ($chave.Current.ToggleState -eq 'On')
    Fotografar microfone
    Clicar 'Ouvir meu microfone'
    Conferir 'ouvir o próprio microfone desliga' ($chave.Current.ToggleState -eq 'Off')

    $toca = Start-Process python -ArgumentList "-c", "`"import winsound; winsound.PlaySound(r'$aqui\voz-com-ruido.wav', winsound.SND_FILENAME)`"" -PassThru
    Start-Sleep 2
    Escolher 'Programas'
    Fotografar programas
    Conferir 'mostra o programa que está tocando' ([bool](Achar 'Volume de Python'))
    $toca | Stop-Process -ErrorAction SilentlyContinue
    Escolher 'Mais'
    Fotografar mais
}
catch {
    Conferir "app: $_ $($_.ScriptStackTrace)" $false
}
$tela = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$foto = [System.Drawing.Bitmap]::new($tela.Width, $tela.Height)
[System.Drawing.Graphics]::FromImage($foto).CopyFromScreen(0, 0, 0, 0, $foto.Size)
$foto.Save("$resultado\tela-inteira.png")
Copy-Item C:\Windows\ServiceProfiles\LocalService\AppData\Local\Temp\EqualizerAPO.log $resultado -ErrorAction SilentlyContinue
Get-WinEvent -FilterHashtable @{LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = (Get-Date).AddMinutes(-10) } -ErrorAction SilentlyContinue |
    Format-List TimeCreated, Message | Out-String | Write-Host

# ---- Instalar por cima, com o app aberto, como quem atualiza ----
$ajustes = "$env:APPDATA\Autonexo Som\ajustes.json"
$guardado = Get-Content $ajustes -Raw
$configuracao = Get-Content $ajuste -Raw
# A limpeza do microfone corta o tom, que não é voz; por isso aqui se mede a voz.
$antesDeAtualizar = Medir voz-com-ruido.wav antes-de-atualizar
$codigo = (Start-Process $Instalador /S -Wait -PassThru).ExitCode
Conferir "instalou por cima (código $codigo)" ($codigo -eq 0)
Conferir 'manteve os ajustes' ((Get-Content $ajustes -Raw) -eq $guardado)
Conferir 'manteve a configuração do motor' ((Get-Content $ajuste -Raw) -eq $configuracao)
$porCima = Medir voz-com-ruido.wav por-cima
Conferir 'a voz passa' ($porCima.alto -gt $vozAntes.alto - 5)
Conferir 'o som ficou igual ao de antes de atualizar' ([math]::Abs($porCima.alto - $antesDeAtualizar.alto) -lt 1)
Conferir 'o motor continua limpando o ruído' ($porCima.baixo -lt $vozAntes.baixo - 15)

# ---- Desinstalar ----
# _?= faz o desinstalador esperar em vez de se copiar para outra pasta.
$codigo = (Start-Process "$pasta\Desinstalar.exe" '/S', "_?=$pasta" -Wait -PassThru).ExitCode
Conferir "desinstalou (código $codigo)" ($codigo -eq 0)
Conferir 'motor saiu do registro' (-not (Test-Path HKLM:\SOFTWARE\EqualizerAPO))
Conferir 'arquivos saíram' (-not (Test-Path "$pasta\AutonexoSom.exe") -and -not (Test-Path $motor))
$depois = Medir tom.wav depois
Conferir 'o som voltou ao que era' ([math]::Abs($depois.alto - $antes.alto) -lt 0.5)
exit $falhas
