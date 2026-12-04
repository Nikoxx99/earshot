using Earshot.Core;
using Earshot.Core.Apple;
using Earshot.Core.Bluetooth;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var cmd = args.FirstOrDefault()?.ToLowerInvariant() ?? "status";
var rest = args.Skip(1).ToArray();

try
{
    switch (cmd)
    {
        case "status":
        case "devices":
            PrintDevices();
            break;
        case "services":
            foreach (var g in ClassicBluetooth.GetEnabledServices(Address(rest)))
                Console.WriteLine($"  {BtServices.Describe(g)}  {g}");
            break;
        case "connect":
            Console.WriteLine(await Headphones(rest).ConnectAsync());
            break;
        case "disconnect":
            Console.WriteLine(await Headphones(rest).DisconnectAsync());
            break;
        case "repair":
            Console.WriteLine(await Headphones(rest).RepairAsync());
            break;
        case "block":
            Headphones(rest).Block();
            Console.WriteLine("Bloqueadas: Windows ya no las conecta solo.");
            break;
        case "unblock":
            Headphones(rest).Unblock(includeVoice: true);
            Console.WriteLine("Desbloqueadas.");
            break;
        case "radio":
            if (rest.FirstOrDefault() is "on" or "off")
                Console.WriteLine(await BluetoothRadio.SetAsync(rest[0] == "on") ? "OK" : "Sin acceso al radio");
            else
                Console.WriteLine($"Radio encendido: {await BluetoothRadio.IsOnAsync()}");
            break;
        case "scan":
            await Scan(rest.Length > 0 ? int.Parse(rest[0]) : 15);
            break;
        case "scanraw":
            await ScanRaw(rest.Length > 0 ? int.Parse(rest[0]) : 10);
            break;
        default:
            Console.WriteLine("""
                earshot-cli status                 Dispositivos emparejados y de audio
                earshot-cli services <mac>         Perfiles activos de un dispositivo
                earshot-cli connect <mac>          Conectar (desbloquea si hace falta)
                earshot-cli disconnect <mac>       Desconectar
                earshot-cli repair <mac>           Reiniciar Bluetooth y reconectar
                earshot-cli block|unblock <mac>    Impedir o permitir que Windows conecte solo
                earshot-cli radio [on|off]         Estado o cambio del radio
                earshot-cli scan [segundos]        Batería y estado de AirPods cercanos (BLE)
                """);
            break;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}
return 0;

static ulong Address(string[] rest)
{
    if (rest.Length > 0 && BtAddress.TryParse(rest[0], out var a)) return a;
    var guess = ClassicBluetooth.GetPairedDevices().FirstOrDefault(d => d.LooksLikeAirPods)
        ?? throw new InvalidOperationException("Indica la MAC del dispositivo.");
    return guess.Address;
}

static HeadphonesController Headphones(string[] rest)
{
    var c = new HeadphonesController(Address(rest));
    c.Log += m => Console.WriteLine($"  · {m}");
    return c;
}

static void PrintDevices()
{
    Console.WriteLine("Emparejados (clásico):");
    foreach (var d in ClassicBluetooth.GetPairedDevices())
        Console.WriteLine($"  {d.AddressText}  {(d.Connected ? "conectado   " : "desconectado")}  audio={d.IsAudio}  {d.Name}");
    Console.WriteLine("Audio Bluetooth:");
    foreach (var d in BluetoothAudio.GetDevices())
    {
        Console.WriteLine($"  {(d.Address is { } a ? BtAddress.Format(a) : "?                ")}  {(d.Connected ? "conectado   " : "desconectado")}  {d.Name}  container={d.ContainerId}");
        foreach (var f in d.FilterIds) Console.WriteLine($"      {f}");
    }
}

static async Task ScanRaw(int seconds)
{
    // Every BLE advertisement, grouped by manufacturer: tells whether the adapter is scanning at all.
    var counts = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
    var watcher = new Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher();
    watcher.Received += (_, a) =>
    {
        var md = a.Advertisement.ManufacturerData.FirstOrDefault();
        var key = md is null ? "(sin fabricante)" : $"0x{md.CompanyId:X4}" + (md.CompanyId == 0x004C && md.Data.Length > 0 ? $" tipo 0x{System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.GetByte(md.Data, 0):X2}" : "");
        counts.AddOrUpdate(key, 1, (_, n) => n + 1);
    };
    watcher.Start();
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    watcher.Stop();
    Console.WriteLine($"Watcher: {watcher.Status}");
    foreach (var (k, v) in counts.OrderByDescending(p => p.Value)) Console.WriteLine($"  {k,-24} {v}");
    if (counts.IsEmpty) Console.WriteLine("  No llegó ningún anuncio BLE.");
}

static async Task Scan(int seconds)
{
    using var scanner = new AirPodsScanner { MinRssi = -100 };
    scanner.Received += ad => Console.WriteLine(
        $"{ad.Timestamp:HH:mm:ss} {ad.ModelName,-22} rssi={ad.Rssi,4}  I={Fmt(ad.Left)}{(ad.LeftCharging ? "+" : " ")} D={Fmt(ad.Right)}{(ad.RightCharging ? "+" : " ")} " +
        $"estuche={Fmt(ad.Case)}{(ad.CaseCharging ? "+" : " ")} oído={ad.PodsInEar} status=0x{ad.Status:X2} lid=0x{ad.LidByte:X2} from={BtAddress.Format(ad.SenderAddress)}");
    scanner.Start();
    Console.WriteLine($"Escuchando {seconds} s (watcher: {scanner.WatcherStatus})...");
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    static string Fmt(int? v) => v is null ? " --" : $"{v,3}";
}
