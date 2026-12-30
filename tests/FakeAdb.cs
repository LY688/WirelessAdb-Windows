// Offline test double. Build as a console exe in an isolated test directory.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

internal static class FakeAdb
{
    private static int Main(string[] args)
    {
        bool state = args.Length == 3 && args[0] == "-s" && args[2] == "get-state";
        if (!state && args.Length != 2)
            return Fail("Unexpected arguments. Pairing codes must come from stdin.");

        string listPath = Environment.GetEnvironmentVariable("WIRELESS_ADB_FAKE_LIST");
        List<string> rows = null;
        if (!string.IsNullOrEmpty(listPath)
            && (args[0] == "devices" || args[0] == "connect" || args[0] == "disconnect"))
        {
            rows = File.Exists(listPath) ? new List<string>(File.ReadAllLines(listPath)) : new List<string>();
            if (args[0] == "devices" && args[1] == "-l")
            {
                Console.WriteLine("List of devices attached");
                foreach (string row in rows)
                    Console.WriteLine(row);
                Console.WriteLine();
                return 0;
            }
        }

        string target = args[1];
        bool service = rows != null && args[0] == "disconnect"
            && target.StartsWith("adb-", StringComparison.Ordinal)
            && target.TrimEnd('.').EndsWith("._adb-tls-connect._tcp", StringComparison.Ordinal);
        int separator = target.LastIndexOf(':');
        int port = 0;
        if (!service && (separator < 1 || !int.TryParse(target.Substring(separator + 1), out port)
            || port < 1 || port > 65535))
            return Fail("Expected address:port.");

        if (port == 37004)
            Thread.Sleep(60000);

        switch (state ? "get-state" : args[0])
        {
            case "connect":
                if (port == 37002)
                    Console.WriteLine("failed to connect to " + target + ": Connection refused (10061)");
                else
                {
                    if (rows != null && !rows.Exists(row => Serial(row) == target))
                    {
                        string status = port == 37003 ? "offline" : port == 37006 ? "unauthorized" : "device";
                        rows.Add(target + " " + status + " product:test model:Test_Phone device:test");
                        File.WriteAllLines(listPath, rows);
                    }
                    Console.WriteLine((port == 37001 ? "already connected to " : "connected to ") + target);
                }
                return 0;
            case "get-state":
                if (port == 37002)
                    return Fail("error: device '" + target + "' not found");
                if (port == 37006)
                    return Fail("error: device unauthorized.");
                Console.WriteLine(port == 37003 ? "offline" : "device");
                return 0;
            case "pair":
                Console.Write("Enter pairing code: ");
                string code = Console.ReadLine();
                if (code == null || code.Length != 6 || !Array.TrueForAll(code.ToCharArray(),
                    c => c >= '0' && c <= '9'))
                    return Fail("Expected six digits on stdin.");
                if (port == 37005)
                    return Fail("error: protocol fault (couldn't read status message): No error");
                Console.WriteLine("Successfully paired to " + target + " [guid=adb-test]");
                return 0;
            case "disconnect":
                // Port 37007 reports success but remains in the next devices listing.
                if (rows != null && port != 37007)
                {
                    if (rows.RemoveAll(row => Serial(row) == target) == 0)
                        return Fail("error: no such device '" + target + "'");
                    File.WriteAllLines(listPath, rows);
                }
                Console.WriteLine("disconnected " + target);
                return 0;
            default:
                return Fail("Unexpected command.");
        }
    }

    private static string Serial(string row)
    {
        return row.TrimStart().Split(new[] { ' ', '\t' }, 2)[0];
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
