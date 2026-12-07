using System;
using System.IO;

namespace TABSAT
{
    /// <summary>
    /// Minimal persisted user preferences, stored beside the backup / edits folders:
    /// %USERPROFILE%\Documents\TABSAT\settings.ini
    /// </summary>
    internal static class Settings
    {
        private static readonly string directory = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.MyDocuments ), "TABSAT" );
        private static readonly string path = Path.Combine( directory, "settings.ini" );

        internal static bool AutoBackup = true;             // Backup on every detected save change by default
        internal static string BackupsDirectory = null;     // null: use BackupsManager.DEFAULT_BACKUP_DIRECTORY

        static Settings()
        {
            load();
        }

        private static void load()
        {
            try
            {
                if( !File.Exists( path ) )
                {
                    return;
                }
                foreach( string line in File.ReadAllLines( path ) )
                {
                    int separator = line.IndexOf( '=' );
                    if( separator <= 0 )
                    {
                        continue;
                    }
                    string key = line.Substring( 0, separator ).Trim();
                    string value = line.Substring( separator + 1 ).Trim();
                    switch( key )
                    {
                        case "autoBackup":
                            AutoBackup = value != "0";
                            break;
                        case "backupsDirectory":
                            BackupsDirectory = value.Length == 0 ? null : value;
                            break;
                    }
                }
            }
            catch( Exception e )
            {
                Console.Error.WriteLine( e.Message );
            }
        }

        internal static void save()
        {
            try
            {
                Directory.CreateDirectory( directory );
                File.WriteAllLines( path, new string[] {
                    "autoBackup=" + ( AutoBackup ? "1" : "0" ),
                    "backupsDirectory=" + ( BackupsDirectory ?? "" )
                } );
            }
            catch( Exception e )
            {
                Console.Error.WriteLine( e.Message );
            }
        }
    }
}
