# GlacierHUD

Aplicativo nativo em **C# (.NET 10)** para macOS que controla o display digital de water coolers **Husky Freezy HKCF300 / HCF300** (protocolo *CPU COOLER V3.0*), rodando leve na **Menu Bar** sem dependências externas (P/Invoke direto para `IOKit`, `AppleSMC`, `Mach` e `AppKit`).

## Recursos

- **Display USB HID em tempo real (1s)**: envia temperatura da CPU/GPU/placa-mãe, uso de CPU/GPU/RAM, RPM do fan e consumo da CPU (W) diretamente para o cooler (`VID 0xAA88`, `PID 0x8666`) via `IOHIDManager` / `IOHIDDeviceSetReport`.
- **Leitura nativa de sensores no macOS (sem `sudo`)**:
  - `AppleSMC` (VirtualSMC / Apple SMC): temperatura da CPU (`TC0P`/`TC0D`/`TC0C..`), consumo da CPU em Watts (`PCPT`/`PCPC`), RPM dos fans (`F0Ac..`) e fallback de placa-mãe/GPU.
  - `IOAccelerator` (`PerformanceStatistics`): temperatura, utilização (%), RPM e consumo da GPU.
  - `Mach` (`host_processor_info`, `host_statistics64`, `sysctl`): uso de CPU (%) e memória RAM (% e GB).
- **App de Menu Bar nativo (`NSStatusBar`)**:
  - Exibe a temperatura atual na barra superior (com opção de exibir GPU junto).
  - Menu com status do cooler, telemetria em tempo real, troca °C/°F, reconexão manual e toggle **"Iniciar com o macOS"** (`~/Library/LaunchAgents/com.glacierhud.cooler.plist`).
- **Modo CLI / diagnóstico**: `--cli` e `--once` para depuração no terminal.

## Requisitos

- macOS 12+ (`x86_64` ou `arm64`)
- [.NET 10 SDK / Runtime](https://dotnet.microsoft.com/)

## Como compilar e usar

### 1. Gerar o `.app` bundle
```bash
chmod +x scripts/build-app.sh
./scripts/build-app.sh
open dist/GlacierHUD.app
```

Para instalar permanentemente na pasta Aplicativos:
```bash
cp -R dist/GlacierHUD.app /Applications/
open /Applications/GlacierHUD.app
```
Depois, clique no ícone de temperatura na Menu Bar e marque **"Iniciar com o macOS"** (faça isso após copiar para `/Applications` para o LaunchAgent apontar para o caminho definitivo).

### 2. Testar pelo terminal (CLI)
```bash
# Enviar 1 pacote de teste e ver os bytes enviados ao cooler
dotnet run --project src/GlacierHUD -- --once

# Monitoramento contínuo no terminal
dotnet run --project src/GlacierHUD -- --cli

# Abrir diretamente na Menu Bar via dotnet
dotnet run --project src/GlacierHUD
```

## Protocolo USB HID (Reverse-Engineered)

- **Dispositivo**: `VID 0xAA88`, `PID 0x8666` (`温度显示HID设备`)
- **Report ID**: `0x00` (Output Report de 10 bytes)
- **Intervalo**: `1000 ms`

| Byte | Campo | Formato |
|-----:|-------|---------|
| `0` | Temperatura da CPU | `uint8` (°C ou °F) |
| `1` | Temperatura da GPU | `uint8` (°C ou °F) |
| `2` | Uso da CPU | `uint8` (`0–100` %) |
| `3` | Uso de Memória RAM | `uint8` (`0–100` %) |
| `4` | Temperatura Placa-mãe | `uint8` (°C ou °F) |
| `5` | Uso da GPU | `uint8` (`0–100` %) |
| `6..7` | Velocidade do Fan (RPM) | `uint16` big-endian (`(rpm >> 8)`, `rpm & 0xFF`) |
| `8..9` | Consumo da CPU (W) | `uint16` big-endian (`(watts >> 8)`, `watts & 0xFF`) |
