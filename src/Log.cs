using System;
using System.IO;
using System.Text;

// Garde les erreurs non bloquantes dans data\erreurs.txt, pour pouvoir comprendre un problème après coup.
static class Log
{
    static readonly object Lock = new object();

    public static void Write(Exception e)
    {
        try
        {
            lock (Lock)
            {
                var file = Path.Combine(Library.Dir, "erreurs.txt");
                Directory.CreateDirectory(Library.Dir);
                if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Build.Version + "  " + e + "\r\n\r\n", Encoding.UTF8);
            }
        }
        catch (IOException) { } // le journal ne doit jamais faire planter l'app
        catch (UnauthorizedAccessException) { }
    }
}
