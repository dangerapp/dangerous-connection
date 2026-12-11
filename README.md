# Dangerous Connection

A free ping monitor for **Pirates Empire** on Windows. It shows your real ping and tells you **where the problem is**: your PC, your home network, your internet provider or the game server.

*[Português abaixo](#português)*

![Dangerous Connection](docs/screenshot.png)

## Download

1. Open [Releases](../../releases/latest) and download `DangerousConnection.zip`.
2. Extract it anywhere and open `DangerousConnection.exe`. There is nothing to install.
3. The app is not digitally signed, so Windows may show "Windows protected your PC". If you trust it, click **More info**, then **Run anyway**. The full source code is in this repository.

Requires 64-bit Windows 10 or 11.

## What it does

- **Live ping** to the game server, with a 5-minute graph.
- **Path to the game**, node by node: your PC, router, provider, carriers, Cloudflare and the game server, with the ping at each step. Hover a node for details.
- **Diagnosis in plain words**, with what to do about it.
- **History** of lag, disconnections, kicks and freezes.
- **Mini mode**: a small window that stays on top of the game. Drag it to move, double-click to go back. Use the game in windowed or borderless mode.
- **Alerts** when something goes wrong.
- **Report** you can save and send to your provider.
- English and Portuguese.

## What it does not do

- It **does not lower your ping** and is not a VPN. The game does not allow playing through a server or VPN.
- It does not change the game, your Windows settings or your connection.
- It does not send your data anywhere. It only makes light connection tests to the game's address and the network nodes on the way (including asking your DNS for their names), and reads the log file the game writes on your PC.

## Build it yourself

Run `compilar.ps1` in PowerShell. It uses the compiler that comes with Windows.

---

## Português

Monitor de ping gratuito para o **Pirates Empire** no Windows. Mostra o teu ping real e diz **onde está o problema**: no teu PC, na tua rede de casa, no teu provedor ou no servidor do jogo.

**Para baixar:** abra [Releases](../../releases/latest), baixe o `DangerousConnection.zip`, extraia e abra o `DangerousConnection.exe`. Não precisa instalar. O app não tem assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Se confiar nele, clique em **Mais informações** e em **Executar assim mesmo**.

**O que faz:** ping ao vivo com gráfico, caminho da conexão nó por nó até o jogo, diagnóstico com a solução, histórico de quedas e travamentos, modo mini por cima do jogo, avisos e relatório para o provedor.

**O que não faz:** não baixa o ping e não é VPN, porque o jogo proíbe jogar por servidor ou VPN. Não altera o jogo nem o Windows e não envia os teus dados para ninguém.

---

Fan-made project, not affiliated with the creators of Pirates Empire. / Projeto de fã, sem ligação com os criadores do Pirates Empire.
