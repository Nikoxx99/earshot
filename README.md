# Earshot

Earshot reemplaza el ícono de Bluetooth de la bandeja de Windows. Está pensado para AirPods y sirve para cualquier audífono Bluetooth. Corrige lo que Windows hace mal:

- **Windows no se los quita al iPhone.** Windows se conecta a los audífonos emparejados al prender o despertar el PC. Earshot apaga los perfiles de audio cuando no los estás usando en el PC, así que Windows no tiene nada que conectar. Cuando le das **Conectar**, los vuelve a prender y conecta.
- **Reconecta cuando se caen.** Al sacar el otro AirPod del estuche, Windows suele perder la conexión. Earshot nota que el estado del estuche acaba de cambiar (lo lee por BLE) y reconecta solo. Si no funciona, reinicia el Bluetooth y reconecta, que es lo mismo que hacías a mano. Si en cambio el iPhone se los llevó, los deja ir.
- **Batería** de cada AirPod y del estuche, en la ventana y en el ícono de la bandeja (el punto se pone rojo con 20 % o menos).
- **Pausa al quitarte un AirPod** y sigue cuando te lo vuelves a poner, como en el iPhone.
- **Audio siempre en alta calidad** (opcional): apaga el micrófono de los audífonos para que Windows nunca pase al modo manos libres, que se oye mono y comprimido.
- **Reparar** en un clic: apaga y prende el Bluetooth y vuelve a conectar.
- Atajo global **Ctrl + Alt + A** para conectar o desconectar.
- Lista de tus otros dispositivos Bluetooth, interruptor del radio, agregar dispositivo, enviar o recibir archivos y configuración, igual que el ícono original.

> Lo que no se puede hacer: tener los AirPods conectados al iPhone y al PC al mismo tiempo. Los AirPods no tienen multipunto Bluetooth. Con una Mac tampoco están conectados a los dos equipos: los equipos de Apple se coordinan por iCloud y se pasan la conexión entre ellos. Earshot hace que el cambio desde el PC sea de un clic o un atajo.

## Instalar

Necesitas Windows 10 2004 o posterior (probado en Windows 11 24H2), el runtime de escritorio de .NET 10 y el SDK de .NET 10 para compilar.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/install.ps1
```

Se instala en `%LOCALAPPDATA%\Programs\Earshot`, sin permisos de administrador, y arranca con Windows (puedes desactivarlo en las opciones).

## Uso

- **Clic** en el ícono de audífonos: abre la ventana con la batería, Conectar o Desconectar, Reparar y las opciones.
- **Clic derecho**: menú rápido con las mismas acciones y opciones.
- Para elegir otros audífonos principales, usa el menú del clic derecho (aparece si tienes más de unos emparejados).

### Línea de comandos

`earshot-cli` sirve para scripts y diagnóstico:

```
earshot-cli status                 Dispositivos emparejados y de audio
earshot-cli connect [mac]          Conectar (desbloquea si hace falta)
earshot-cli disconnect [mac]       Desconectar
earshot-cli repair [mac]           Reiniciar Bluetooth y reconectar
earshot-cli block|unblock [mac]    Impedir o permitir que Windows conecte solo
earshot-cli scan [segundos]        Batería y estado de AirPods cercanos (BLE)
```

Sin MAC, usa los primeros AirPods emparejados.

## Cómo funciona

| Qué | Cómo |
| --- | --- |
| Conectar y desconectar | `IKsControl` con `KSPROPSETID_BtAudio` / `KSPROPERTY_ONESHOT_RECONNECT` / `ONESHOT_DISCONNECT` sobre el driver de audio Bluetooth. Es lo mismo que hace Configuración de Windows. |
| Bloquear la conexión automática | `BluetoothSetServiceState` apaga A2DP, AVRCP y manos libres. Sin perfiles no hay driver de audio y Windows no tiene qué conectar. Al conectar se vuelven a prender; Windows tarda unos segundos en reinstalar el audio. |
| Batería, estuche y oído | Anuncio BLE de "proximity pairing" de Apple (fabricante `0x004C`, tipo `0x07`), que viaja sin cifrar. Se filtra por modelo y por la señal más fuerte para no leer los AirPods de otra persona. |
| Reparar | `Windows.Devices.Radios` apaga y prende el radio. |
| Pausar y seguir | `GlobalSystemMediaTransportControlsSessionManager`. |
| Avisos de conexión | `IMMNotificationClient` de Core Audio. |

Los ajustes se guardan en `%APPDATA%\Earshot\settings.json`.

### Desinstalar

1. Desactiva "Conectar solo cuando yo lo pida" para que Windows recupere el control de los audífonos.
2. Desactiva "Iniciar con Windows".
3. Cierra Earshot y borra `%LOCALAPPDATA%\Programs\Earshot` y `%APPDATA%\Earshot`.

## Desarrollo

```powershell
dotnet build Earshot.slnx
```

- `src/Earshot.Core`: Bluetooth clásico, audio, BLE, radio y medios. No tiene interfaz.
- `src/Earshot`: app de bandeja (WinForms, con la ventana dibujada a mano al estilo de Windows 11).
- `src/Earshot.Cli`: herramienta de consola.
- `tools/make-icon.ps1`: regenera el ícono de la app.

Licencia MIT.
