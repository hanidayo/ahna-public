# 아나 서명 인증서 만들기 — 저장소 주인이 처음 한 번만 실행합니다(Windows).
# PowerShell 창에 아래 한 줄을 붙여 넣어 실행합니다(파일을 내려받을 필요 없음):
#   powershell -NoProfile -ExecutionPolicy Bypass -STA -Command "iex ((irm https://raw.githubusercontent.com/hanidayo/ahna-public/main/scripts/windows/make-sign-cert.ps1).TrimStart([char]0xFEFF))"
# 만든 인증서로 GitHub Actions가 Windows 공유 창 등록 패키지에 서명합니다.
# 결과: 문서 폴더에 백업 파일(아나-서명-인증서.pfx) + GitHub Secrets에 넣을 값 두 개(WINDOWS_SIGN_PFX, WINDOWS_SIGN_PASSWORD).
$Repo = "hanidayo/ahna-public"
$ErrorActionPreference = "Stop"
# 창(WPF)은 STA에서만 뜹니다. 아니면 STA로 다시 실행
if ([Threading.Thread]::CurrentThread.ApartmentState -ne "STA" -and $PSCommandPath) {
  Start-Process powershell.exe -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-STA", "-File", "`"$PSCommandPath`"")
  return
}
try {
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms

[xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
  Title="아나 서명 인증서 만들기" Width="560" SizeToContent="Height" WindowStartupLocation="CenterScreen"
  WindowStyle="None" AllowsTransparency="True" Background="Transparent" ResizeMode="NoResize" FontFamily="Malgun Gothic" FontSize="14">
  <Window.Resources>
    <Style x:Key="Pill" TargetType="Button">
      <Setter Property="Foreground" Value="#2A3B52"/><Setter Property="Background" Value="#EEF3FA"/><Setter Property="FontWeight" Value="Bold"/>
      <Setter Property="Height" Value="42"/><Setter Property="Padding" Value="20,0"/><Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
        <Border x:Name="b" CornerRadius="21" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
          <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border>
        <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Opacity" Value="0.88"/></Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter TargetName="b" Property="Opacity" Value="0.45"/></Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key="Primary" TargetType="Button" BasedOn="{StaticResource Pill}">
      <Setter Property="Foreground" Value="White"/><Setter Property="Background" Value="#005FB8"/>
    </Style>
    <Style TargetType="PasswordBox">
      <Setter Property="Height" Value="44"/><Setter Property="Padding" Value="14,0"/><Setter Property="VerticalContentAlignment" Value="Center"/>
      <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="PasswordBox">
        <Border CornerRadius="16" Background="#F2F5FA" BorderBrush="#DCE3EE" BorderThickness="1"><ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}" VerticalAlignment="Center"/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType="TextBox">
      <Setter Property="IsReadOnly" Value="True"/><Setter Property="FontFamily" Value="Consolas"/><Setter Property="FontSize" Value="12"/>
      <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TextBox">
        <Border CornerRadius="14" Background="#F2F5FA" Padding="12,10"><ScrollViewer x:Name="PART_ContentHost"/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </Window.Resources>
  <Border Margin="22" CornerRadius="28" Background="#E9EEF6">
    <Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="6" Opacity="0.25" Color="#28467F"/></Border.Effect>
    <StackPanel Margin="28,22,28,26">
      <DockPanel x:Name="Bar" Background="Transparent" Margin="0,0,0,14">
        <Button x:Name="Close" DockPanel.Dock="Right" Content="✕" Width="36" Height="36" Padding="0" Style="{StaticResource Pill}" ToolTip="닫기"/>
        <StackPanel Orientation="Horizontal">
          <Border Width="52" Height="52" CornerRadius="18" Background="#005FB8">
            <TextBlock Text="✈" Foreground="White" FontSize="22" HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <StackPanel Margin="14,2,0,0">
            <TextBlock Text="아나 서명 인증서 만들기" FontSize="20" FontWeight="Black" Foreground="#1B1B1B"/>
            <TextBlock Text="Windows 공유 창 등록에 쓰는 아나 전용 인증서 · 처음 한 번만" Foreground="#4A5568" FontSize="13" Margin="0,2,0,0"/>
          </StackPanel>
        </StackPanel>
      </DockPanel>

      <Border x:Name="Step1" CornerRadius="24" Background="White" Padding="20">
        <StackPanel>
          <TextBlock Text="비밀번호 정하기" FontWeight="Bold" Foreground="#4A5568" FontSize="13"/>
          <TextBlock TextWrapping="Wrap" Foreground="#5C6573" FontSize="13" Margin="0,4,0,12" Text="백업 파일을 열 때 쓰는 비밀번호예요. 8자 이상으로 정하고 잊지 않게 적어 두세요."/>
          <PasswordBox x:Name="Pw1"/>
          <PasswordBox x:Name="Pw2" Margin="0,10,0,0"/>
          <TextBlock x:Name="Hint" Text="같은 비밀번호를 한 번 더 넣어 주세요" Foreground="#5C6573" FontSize="12" Margin="4,8,0,0"/>
          <Button x:Name="Make" Content="인증서 만들기" Style="{StaticResource Primary}" Margin="0,14,0,0" IsEnabled="False"/>
        </StackPanel>
      </Border>

      <Border x:Name="Step2" CornerRadius="24" Background="White" Padding="20" Visibility="Collapsed">
        <StackPanel>
          <TextBlock Text="다 됐어요! 아래 두 값을 GitHub에 넣어 주세요" FontWeight="Bold" Foreground="#0F7A45" FontSize="14"/>
          <TextBlock TextWrapping="Wrap" Foreground="#5C6573" FontSize="13" Margin="0,4,0,12" Text="[GitHub 열기] → New repository secret → 이름과 값을 붙여 넣고 저장. 두 번 하면 끝이에요."/>
          <DockPanel Margin="0,0,0,6"><Button x:Name="CopyPfx" DockPanel.Dock="Right" Content="복사" Height="32" Style="{StaticResource Pill}"/>
            <TextBlock Text="WINDOWS_SIGN_PFX" FontWeight="Bold" VerticalAlignment="Center"/></DockPanel>
          <TextBox x:Name="PfxText" Height="64" TextWrapping="Wrap"/>
          <DockPanel Margin="0,12,0,6"><Button x:Name="CopyPw" DockPanel.Dock="Right" Content="복사" Height="32" Style="{StaticResource Pill}"/>
            <TextBlock Text="WINDOWS_SIGN_PASSWORD" FontWeight="Bold" VerticalAlignment="Center"/></DockPanel>
          <TextBlock Text="방금 정한 비밀번호 (보안상 화면에 보이지 않아요 · [복사]로 붙여 넣기)" Foreground="#5C6573" FontSize="12"/>
          <TextBlock x:Name="Saved" TextWrapping="Wrap" Foreground="#5C6573" FontSize="12" Margin="0,14,0,0"/>
          <Button x:Name="OpenGitHub" Content="GitHub 열기" Style="{StaticResource Primary}" Margin="0,14,0,0"/>
        </StackPanel>
      </Border>
      <TextBlock x:Name="Err" Foreground="#B42318" TextWrapping="Wrap" Margin="4,10,0,0" Visibility="Collapsed"/>
    </StackPanel>
  </Border>
</Window>
"@

$window = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
function C($name) { $window.FindName($name) }
$pw1 = C "Pw1"; $pw2 = C "Pw2"; $hint = C "Hint"; $make = C "Make"; $err = C "Err"
(C "Bar").Add_MouseLeftButtonDown({ $window.DragMove() })
(C "Close").Add_Click({ $window.Close() })
$check = {
  $a = $pw1.Password; $b = $pw2.Password
  if ($a.Length -lt 8) { $hint.Text = "8자 이상으로 정해 주세요"; $make.IsEnabled = $false }
  elseif ($a -ne $b) { $hint.Text = "두 비밀번호가 같지 않아요"; $make.IsEnabled = $false }
  else { $hint.Text = "좋아요!"; $make.IsEnabled = $true }
}
$pw1.Add_PasswordChanged($check); $pw2.Add_PasswordChanged($check)

$script:password = ""
$make.Add_Click({
  try {
    $err.Visibility = "Collapsed"
    $script:password = $pw1.Password
    $cert = New-SelfSignedCertificate -Type Custom -Subject "CN=Ahna Open Source" -FriendlyName "아나 서명 (Ahna Open Source)" `
      -KeyUsage DigitalSignature -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyExportPolicy Exportable `
      -CertStoreLocation "Cert:\CurrentUser\My" -NotAfter (Get-Date).AddYears(30) `
      -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
    $secure = ConvertTo-SecureString $script:password -AsPlainText -Force
    $file = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "아나-서명-인증서.pfx"
    if (Test-Path $file) { $file = Join-Path ([Environment]::GetFolderPath("MyDocuments")) ("아나-서명-인증서-" + (Get-Date -Format "yyyyMMdd-HHmmss") + ".pfx") }
    Export-PfxCertificate -Cert $cert -FilePath $file -Password $secure | Out-Null
    Remove-Item ("Cert:\CurrentUser\My\" + $cert.Thumbprint) -Force
    (C "PfxText").Text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file))
    (C "Saved").Text = "백업 파일: $file`n이 파일과 비밀번호는 안드로이드 서명 키처럼 안전한 곳에 보관하세요. 잃어버리면 모두 공유 창 등록을 다시 해야 해요."
    (C "Step1").Visibility = "Collapsed"; (C "Step2").Visibility = "Visible"
  } catch { $err.Text = "만들지 못했어요: " + $_.Exception.Message; $err.Visibility = "Visible" }
})
(C "CopyPfx").Add_Click({ [Windows.Clipboard]::SetText((C "PfxText").Text); (C "CopyPfx").Content = "복사됨" })
(C "CopyPw").Add_Click({ [Windows.Clipboard]::SetText($script:password); (C "CopyPw").Content = "복사됨" })
(C "OpenGitHub").Add_Click({ Start-Process "https://github.com/$Repo/settings/secrets/actions/new" })
$window.ShowDialog() | Out-Null
} catch {
  # 무엇이 잘못됐는지 창으로 보여 주고(바로 닫히지 않게) 끝냅니다.
  $message = "인증서 만들기 창을 열지 못했어요.`n`n" + $_.Exception.Message + "`n`n위치: " + $_.InvocationInfo.PositionMessage
  try { [System.Windows.Forms.MessageBox]::Show($message, "아나 서명 인증서 만들기") | Out-Null } catch { Write-Host $message; Read-Host "Enter를 누르면 닫힙니다" }
}
