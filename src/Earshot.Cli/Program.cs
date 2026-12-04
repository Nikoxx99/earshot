using Earshot.Core;
using Earshot.Core.Apple;
using Earshot.Core.Bluetooth;
using static Earshot.Core.Lang;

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
            Console.WriteLine(T("Bloqueadas: Windows ya no las conecta solo.", "Blocked: Windows won't auto-connect them anymore."));
            break;
        case "unblock":
            Headphones(rest).Unblock(includeVoice: true);
            Console.WriteLine(T("Desbloqueadas.", "Unblocked."));
            break;
        case "radio":
            if (rest.FirstOrDefault() is "on" or "off")
                Console.WriteLine(await BluetoothRadio.SetAsync(rest[0] == "on") ? "OK" : T("Sin acceso al radio", "No access to the radio"));
            else
                Console.WriteLine($"{T("Radio encendido", "Radio on")}: {await BluetoothRadio.IsOnAsync()}");
            break;
        case "scan":
            await Scan(rest.Length > 0 ? int.Parse(rest[0]) : 15);
            break;
        case "scanraw":
            await ScanRaw(rest.Length > 0 ? int.Parse(rest[0]) : 10);
            break;
        default:
            Console.WriteLine(T("""
                earshot-cli status                 Dispositivos emparejados y de audio
                earshot-cli services <mac>         Perfiles activos de un dispositivo
                earshot-cli connect <mac>          Conectar (desbloquea si hace falta)
                earshot-cli disconnect <mac>       Desconectar
                earshot-cli repair <mac>           Reiniciar Bluetooth y reconectar
                earshot-cli block|unblock <mac>    Impedir o permitir que Windows conecte solo
                earshot-cli radio [on|off]         Estado o cambio del radio
                earshot-cli scan [segundos]        Batería y estado de AirPods cercanos (BLE)
                """, """
                earshot-cli status                 Paired and audio devices
                earshot-cli services <mac>         Enabled profiles of a device
                earshot-cli connect <mac>          Connect (unblocks if needed)
                earshot-cli disconnect <mac>       Disconnect
                earshot-cli repair <mac>           Restart Bluetooth and reconnect
                earshot-cli block|unblock <mac>    Stop or allow Windows auto-connecting them
                earshot-cli radio [on|off]         Bluetooth radio state
                earshot-cli scan [seconds]         Battery and state of nearby AirPods (BLE)
                """));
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
        ?? throw new InvalidOperationException(T("Indica la MAC del dispositivo.", "Pass the device's MAC address."));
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
    var on = T("conectado   ", "connected   ");
    var off = T("desconectado", "disconnected");
    Console.WriteLine(T("Emparejados (clásico):", "Paired (classic):"));
    foreach (var d in ClassicBluetooth.GetPairedDevices())
        Console.WriteLine($"  {d.AddressText}  {(d.Connected ? on : off)}  audio={d.IsAudio}  {d.Name}");
    Console.WriteLine(T("Audio Bluetooth:", "Bluetooth audio:"));
    foreach (var d in BluetoothAudio.GetDevices())
    {
        Console.WriteLine($"  {(d.Address is { } a ? BtAddress.Format(a) : "?                ")}  {(d.Connected ? on : off)}  {d.Name}  container={d.ContainerId}");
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
        var key = md is null ? T("(sin fabricante)", "(no manufacturer)") : $"0x{md.CompanyId:X4}" + (md.CompanyId == 0x004C && md.Data.Length > 0 ? $" {T("tipo", "type")} 0x{System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.GetByte(md.Data, 0):X2}" : "");
        counts.AddOrUpdate(key, 1, (_, n) => n + 1);
    };
    watcher.Start();
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    watcher.Stop();
    Console.WriteLine($"Watcher: {watcher.Status}");
    foreach (var (k, v) in counts.OrderByDescending(p => p.Value)) Console.WriteLine($"  {k,-24} {v}");
    if (counts.IsEmpty) Console.WriteLine(T("  No llegó ningún anuncio BLE.", "  No BLE advertisements received."));
}

static async Task Scan(int seconds)
{
    using var scanner = new AirPodsScanner { MinRssi = -100 };
    scanner.Received += ad => Console.WriteLine(
        $"{ad.Timestamp:HH:mm:ss} {ad.ModelName,-22} rssi={ad.Rssi,4}  {T("I", "L")}={Fmt(ad.Left)}{(ad.LeftCharging ? "+" : " ")} {T("D", "R")}={Fmt(ad.Right)}{(ad.RightCharging ? "+" : " ")} " +
        $"{T("estuche", "case")}={Fmt(ad.Case)}{(ad.CaseCharging ? "+" : " ")} {T("oído", "in-ear")}={ad.PodsInEar} status=0x{ad.Status:X2} lid=0x{ad.LidByte:X2} from={BtAddress.Format(ad.SenderAddress)}");
    scanner.Start();
    Console.WriteLine(T($"Escuchando {seconds} s (watcher: {scanner.WatcherStatus})...", $"Listening for {seconds} s (watcher: {scanner.WatcherStatus})..."));
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    static string Fmt(int? v) => v is null ? " --" : $"{v,3}";
}
