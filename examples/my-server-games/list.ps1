# Netbeast runs this and reads what it prints: a list of games as JSON.
$root = "D:\My Games"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$games = @()
if (Test-Path $root) {
  foreach ($dir in Get-ChildItem $root -Directory) {
    # the biggest program in the folder is usually the game
    $exe = Get-ChildItem $dir.FullName -Filter *.exe -Recurse | Sort-Object Length -Descending | Select-Object -First 1
    if ($exe) { $games += @{ id = $dir.Name; name = $dir.Name; folder = $dir.FullName; exe = $exe.FullName } }
  }
}
ConvertTo-Json @{ games = $games } -Depth 4
