
using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

class Program
{
    static readonly Guid ServiceId = Guid.Parse("8b7e1000-7c4a-4f3d-9a11-123456789abc");
    static readonly Guid CharacteristicId = Guid.Parse("8b7e1001-7c4a-4f3d-9a11-123456789abc");

    static async Task Main()
    {
        using var server = new TcpListener(IPAddress.Loopback, 8765);
        server.Start();
        Console.WriteLine("Waiting for Python on port 8765...");

        using var client = await server.AcceptTcpClientAsync();
        using var writer = new System.IO.StreamWriter(client.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };

        Console.WriteLine("Python connected. Searching for S3_PIANO...");

        var devices = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelector());
        var info = devices.FirstOrDefault(d => d.Name == "S3_PIANO");

        if (info == null)
        {
            Console.WriteLine("S3_PIANO not found. Check that the ESP32 is powered on and advertising.");
            return;
        }

        using var device = await BluetoothLEDevice.FromIdAsync(info.Id);

        if (device == null)
        {
            Console.WriteLine("Could not open S3_PIANO.");
            return;
        }

        var services = await device.GetGattServicesForUuidAsync(ServiceId);

        if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
        {
            Console.WriteLine("BLE service not found.");
            return;
        }

        var service = services.Services[0];
        var characteristics = await service.GetCharacteristicsForUuidAsync(CharacteristicId);

        if (characteristics.Status != GattCommunicationStatus.Success || characteristics.Characteristics.Count == 0)
        {
            Console.WriteLine("BLE characteristic not found.");
            return;
        }

        var characteristic = characteristics.Characteristics[0];

        characteristic.ValueChanged += async (_, args) =>
        {
            try
            {
                var reader = DataReader.FromBuffer(args.CharacteristicValue);
                var bytes = new byte[reader.UnconsumedBufferLength];
                reader.ReadBytes(bytes);
                var message = Encoding.UTF8.GetString(bytes);
                await writer.WriteLineAsync(message);
                Console.WriteLine(message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Forwarding error: " + ex.Message);
            }
        };

        var result = await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
            GattClientCharacteristicConfigurationDescriptorValue.Notify);

        if (result != GattCommunicationStatus.Success)
        {
            Console.WriteLine("Could not enable BLE notifications: " + result);
            return;
        }

        Console.WriteLine("Connected to S3_PIANO. Receiving notifications.");
        await Task.Delay(-1);
    }
}
