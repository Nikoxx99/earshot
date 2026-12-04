# Earshot: AirPods que funcionan bien en Windows

**Earshot es una app gratuita y de código abierto para Windows 10 y 11 que corrige cómo Windows maneja los AirPods y otros audífonos Bluetooth.** Reemplaza el ícono de Bluetooth de la bandeja. Windows deja de quitarle los AirPods al iPhone, y Earshot los reconecta cuando se caen al abrir el estuche. También muestra la batería de cada AirPod y del estuche, y pausa la música cuando te quitas uno.

[Read in English](README.md)

<p align="center"><img src="docs/screenshot-es.png" width="420" alt="Panel de Earshot en la bandeja de Windows 11 con los AirPods Pro, los botones Conectar y Reparar y las opciones"></p>

## Qué corrige

- **Windows no se los quita al iPhone.** Windows se conecta a los audífonos emparejados al prender o despertar el PC. Con **Conectar solo cuando yo lo pida**, Earshot apaga los perfiles de audio mientras no los usas en el PC, así que Windows no tiene nada que conectar. Cuando le das **Conectar** (o **Ctrl + Alt + A**), los vuelve a prender y conecta.
- **Reconecta cuando se caen.** Al sacar el otro AirPod del estuche, Windows suele perder la conexión. Earshot nota por BLE que el estuche o un AirPod acaba de cambiar de estado y reconecta solo. Si no funciona, reinicia el Bluetooth y reconecta. Si el iPhone se los llevó, los deja ir.
- **Batería** de cada AirPod y del estuche, en el panel y en el ícono de la bandeja (el punto se pone rojo con 20 % o menos), con aviso de batería baja.
- **Pausa al quitarte un AirPod** y sigue cuando te lo vuelves a poner.
- **Audio siempre en alta calidad** (opcional): apaga el micrófono de los audífonos en el PC para que Windows nunca pase al modo manos libres, que se oye mono y comprimido.
- **Reparar** en un clic: apaga y prende el Bluetooth y vuelve a conectar.
- Lo mismo que el ícono original: interruptor del radio, tus otros dispositivos, agregar dispositivo, enviar o recibir archivos y configuración.

Los AirPods no pueden estar conectados al iPhone y al PC al mismo tiempo, porque no tienen multipunto Bluetooth. Con una Mac tampoco: los equipos de Apple se pasan la conexión entre ellos por iCloud. Earshot hace que pasarlos al PC sea un clic o un atajo, y que Windows los suelte cuando no los usas.

## Descargar e instalar

1. Instala el [runtime de escritorio de .NET 10 (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) si no lo tienes.
2. Descarga `Earshot-<versión>-win-x64.zip` de la [última versión](https://github.com/Nikoxx99/earshot/releases/latest).
3. Descomprímelo en una carpeta que vayas a conservar, por ejemplo `%LOCALAPPDATA%\Programs\Earshot`, y abre `Earshot.exe`.

No necesita permisos de administrador y arranca con Windows (lo puedes desactivar en las opciones). La app no está firmada, así que SmartScreen puede avisarte la primera vez: elige *Más información → Ejecutar de todas formas*.

Para compilarla tú mismo necesitas el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
git clone https://github.com/Nikoxx99/earshot
cd earshot
powershell -NoProfile -ExecutionPolicy Bypass -File tools/install.ps1
```

## Uso

- **Clic** en el ícono de audífonos: batería, Conectar o Desconectar, Reparar y opciones.
- **Clic derecho**: menú rápido con las mismas acciones y opciones. Si tienes varios audífonos emparejados, ahí eliges los principales.
- **Ctrl + Alt + A** desde cualquier lugar: conectar o desconectar.
- `earshot-cli` viene incluido para scripts y diagnóstico. Los comandos están en el [README en inglés](README.md#command-line).

## Preguntas frecuentes

### ¿Por qué se desconectan mis AirPods de Windows cuando saco el otro del estuche?

Al abrir el estuche, los AirPods vuelven a decidir cuál es el principal, y Windows a menudo pierde el enlace de audio en vez de seguir el cambio. Earshot ve el cambio del estuche por BLE y reconecta al instante. Si el enlace se queda trabado, reinicia el radio Bluetooth y reconecta.

### ¿Cómo evito que Windows 11 se conecte solo a mis AirPods?

Activa **Conectar solo cuando yo lo pida**. Earshot apaga los servicios A2DP, AVRCP y manos libres de esos audífonos mientras no los usas, así que Windows no puede conectarse al prender ni al despertar el PC, y el iPhone se queda con ellos.

### ¿Se puede ver la batería de los AirPods en Windows?

Sí, la de cada AirPod y la del estuche, y cuáles se están cargando. Abre el estuche cerca del PC o ponte un AirPod para que Earshot reciba su señal BLE.

### ¿Envía datos a algún lado?

No. No tiene código de red, analítica ni telemetría. Los ajustes quedan en `%APPDATA%\Earshot\settings.json`.

### ¿Puedo cambiar el idioma?

Earshot sale en español si Windows está en español y en inglés si no. Para fijar uno, pon `"Language": "es"` o `"en"` en `%APPDATA%\Earshot\settings.json` y vuelve a abrir Earshot.

## Desinstalar

1. Desactiva **Conectar solo cuando yo lo pida** para que Windows vuelva a manejar los audífonos.
2. Desactiva **Iniciar con Windows**.
3. Cierra Earshot y borra su carpeta y `%APPDATA%\Earshot`.

Licencia [MIT](LICENSE). Sin relación con Apple ni Microsoft. AirPods es una marca de Apple Inc.
