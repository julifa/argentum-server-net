using Legacy;

namespace Server
{
    internal class Program
    {
        static void Main(string[] args)
        {
            // Diagnostico: si el proceso muere por una excepcion no controlada, queremos el
            // stack trace completo en disco. Sin esto solo se ve una linea suelta en consola
            // y se pierde el contexto real de la caida.
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                try
                {
                    string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "crash.log");
                    string texto = $"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} UNHANDLED ==={Environment.NewLine}{e.ExceptionObject}{Environment.NewLine}{Environment.NewLine}";
                    System.IO.File.AppendAllText(path, texto);
                    Console.WriteLine("!!! EXCEPCION NO CONTROLADA, ver logs/crash.log");
                    Console.WriteLine(e.ExceptionObject);
                }
                catch
                {
                    // Nunca dejar que el propio logger tape la excepcion original.
                }
            };

            General.Main();
        }
    }
}
