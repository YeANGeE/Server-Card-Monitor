param([switch]$Verify)
$ErrorActionPreference = 'Stop'
$appId = 'Spectrum.ResourceMonitor'
$null = [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.ToastNotifier, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.NotificationSetting, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.ToastNotificationHistory, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.ToastNotification, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType=WindowsRuntime]
$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($appId)
if ($null -ne $notifier.Setting -and [int]$notifier.Setting -ne 0) { throw "Windows notification setting: $($notifier.Setting)" }
$xml = New-Object Windows.Data.Xml.Dom.XmlDocument
$title = [Security.SecurityElement]::Escape($env:SPECTRUM_TOAST_TITLE)
$body = [Security.SecurityElement]::Escape($env:SPECTRUM_TOAST_BODY)
$xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text>$title</text><text>$body</text></binding></visual></toast>")
$toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
$toast.Group = 'gpu'
$toast.Tag = [Guid]::NewGuid().ToString('N').Substring(0, 12)
$toast.ExpirationTime = [DateTimeOffset]::Now.AddMinutes(10)
$notifier.Show($toast)
if ($Verify) {
    for ($i = 0; $i -lt 12; $i++) {
        Start-Sleep -Milliseconds 250
        $history = [Windows.UI.Notifications.ToastNotificationManager]::History.GetHistory($appId)
        if ($history | Where-Object Tag -eq $toast.Tag) { Write-Output 'Verified in Windows notification history'; return }
    }
    throw 'Toast submitted but not found in notification history'
}
