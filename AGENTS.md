# Earshot: notas para agentes

App de bandeja para Windows que reemplaza el ícono de Bluetooth y maneja AirPods (conectar, bloquear la autoconexión de Windows, batería por BLE). C# .NET 10, WinForms dibujado a mano. Lee el README para el producto.

## Compilar y probar

- SDK: `C:\Users\Alcinos\tools\dotnet\dotnet.exe` (no está en el PATH del sistema). `dotnet build Earshot.slnx`.
- Probar sin interfaz: `earshot-cli status|services|connect|disconnect|block|unblock|repair|scan`.
- Abrir el panel de una instancia en marcha: ejecuta `Earshot.exe` otra vez (instancia única; la segunda le pide abrir el panel).
- Instalar la versión de uso diario: `tools/install.ps1`. Así "Iniciar con Windows" apunta a `%LOCALAPPDATA%\Programs\Earshot` y no a `bin\Debug`.

## Lo aprendido

- `KSPROPSETID_BtAudio` = `{7FA06C40-B8F6-4C7E-8556-E8C33A12E54D}`, RECONNECT = 0, DISCONNECT = 1, flags `KSPROPERTY_TYPE_GET`. Verificado con AirPods Pro 2: conecta en menos de 1 s si el enlace ACL sigue vivo.
- `BluetoothSetServiceState` funciona sin administrador. Apagar los 4 perfiles tarda unos 13 s. Al volver a prenderlos, el filtro de manos libres (`bthhfenum`) aparece antes que el de A2DP (`bthenum`). Hay que esperar al de A2DP antes de mandar RECONNECT; puede tardar más de 30 s.
- El modelo en el anuncio BLE es el PID de Apple con los bytes invertidos: PID `0x2024` (en el id del driver, `vid&0001004c_pid&2024`) corresponde al modelo `0x2420` (AirPods Pro 2 USB-C).
- `Select-Object -First N` en PowerShell corta el pipe y el exe sale con 255. No es un fallo del CLI.
- El adaptador del PC de desarrollo es un dongle CSR genérico (`USB\VID_0A12&PID_0001`). Algunos fallos de reconexión pueden venir del dongle y no del código.
