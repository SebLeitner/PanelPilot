// Build with the Windows .NET Framework compiler. Same source for CLI and keys.
using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;

class ControlClient
{
    static int Main(string[] args)
    {
        string exe = Process.GetCurrentProcess().MainModule.FileName;
        string stem = Path.GetFileNameWithoutExtension(exe);
        bool cli = stem.Equals("PanelPilotCtl", StringComparison.OrdinalIgnoreCase);
        try {
            string cmd = cli ? string.Join(" ", args) : "name " + stem.Substring(3);
            if (cmd.Length == 0 || cmd.IndexOfAny(new char[]{'\r','\n'}) >= 0 || Encoding.UTF8.GetByteCount(cmd)>1024)
                throw new ArgumentException("status | list | next | previous | select 2 | name SkyView");
            string id = "PanelPilot.v1." + WindowsIdentity.GetCurrent().User.Value + "." + Process.GetCurrentProcess().SessionId;
            using (var pipe = new NamedPipeClientStream(".", id, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification)) {
                pipe.Connect(1500);
                Task<string> request = Task.Run(async delegate {
                    byte[] data = Encoding.UTF8.GetBytes(cmd + "\n");
                    await pipe.WriteAsync(data,0,data.Length);
                    return await new StreamReader(pipe, Encoding.UTF8).ReadLineAsync();
                });
                if (!request.Wait(8000)) throw new TimeoutException();
                string result = request.Result;
                if (result == null) throw new IOException("Keine Antwort");
                if (cli) { Console.OutputEncoding = Encoding.UTF8; Console.WriteLine(result); }
                if (result.Contains("\"ok\":true")) return 0;
                if (!cli) Log(exe, result);
                return 1;
            }
        } catch(Exception e) {
            string error = e.GetBaseException().Message;
            if (cli) Console.Error.WriteLine(error);
            else Log(exe, error);
            return 2;
        }
    }

    static void Log(string exe, string error)
    {
        try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(exe), "Tabwechsel.log"),
            DateTime.Now.ToString("s") + " " + Path.GetFileName(exe) + " " + error + Environment.NewLine); }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
    }
}
