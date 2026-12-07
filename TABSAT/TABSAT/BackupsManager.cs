using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using static TABSAT.MainWindow;

namespace TABSAT
{
    class BackupsManager
    {
        /*
         *  Each active save file can be checksummed, and that compared to a sorted set of checksums from the backups directory tree.
         *  
         *  Assumes no user manual modification inside backup directory. Could instead watch it too (including subdirs)?
         *  
         *  Each save file has a base name, which also determines the paired check file, and related pair of _Backup save and check files.
         *  Strip _Backup when it exists, for the purposes of top level folder game naming?
         *  
         *  Ideally, but not always (because of manual interference?), a backup file pair will be found (indirectly) under a directory with the save file base name.
         *  Ideally, but not always, the intermediary directory will have the LastWriteTimeUtc (from their existence in the active saves directory) formatted into the name.
         *  
         *  When checksumming backups, if any duplicates are discovered, determine the oldest, and remove the newer, along with their paired check file, and potentially parent directory if now empty?
         */

        /*
        internal enum State
        {
            IDLE,
            CHECKSUMMING_BACKUPS,
            CHECKSUMMING_ACTIVES,
            BACKING_UP,
            RESTORING
        }
        */
        private const string LAST_WRITE_UTC_FORMAT = "yyyyMMdd HHmmss fff";

        internal static readonly string DEFAULT_BACKUP_DIRECTORY = Environment.GetFolderPath( Environment.SpecialFolder.MyDocuments ) + @"\TABSAT\saves";

        /// <summary>Beijing time is a fixed UTC+8 offset, no DST.</summary>
        internal static readonly TimeSpan BEIJING_OFFSET = TimeSpan.FromHours( 8 );

        /// <summary>The game keeps the previous version of a save as "&lt;name&gt;_Backup".</summary>
        internal const string GAME_BACKUP_SUFFIX = "_Backup";

        internal static bool isGameBackup( string baseName )
        {
            return baseName != null && baseName.EndsWith( GAME_BACKUP_SUFFIX, StringComparison.OrdinalIgnoreCase );
        }

        /// <summary>The playable save name behind a name, stripping the game's "_Backup" suffix when present.</summary>
        internal static string playableName( string baseName )
        {
            return isGameBackup( baseName ) ? baseName.Substring( 0, baseName.Length - GAME_BACKUP_SUFFIX.Length ) : baseName;
        }

        public class ActiveSaveEntry
        {
            internal readonly string name;
            internal readonly DateTime lastWriteUtc;

            internal ActiveSaveEntry( string n, DateTime u )
            {
                name = n;
                lastWriteUtc = u;
            }

            public string Name
            {
                get { return name; }
            }

            public override string ToString()
            {
                return name + "    " + formatBeijing( lastWriteUtc );
            }
        }

        /// <summary>Save timestamps in Beijing time, to the minute (enough to tell saves apart).</summary>
        internal static string formatBeijing( DateTime utc )
        {
            return utc.Add( BEIJING_OFFSET ).ToString( "yyyy-MM-dd HH:mm" );
        }

        /// <summary>Backup version timestamps in Beijing time, to the second (versions can be close together).</summary>
        internal static string formatBeijingLong( DateTime utc )
        {
            return utc.Add( BEIJING_OFFSET ).ToString( "yyyy-MM-dd HH:mm:ss" );
        }

        public class ActiveSavesChangedEventArgs : EventArgs
        {
            public ICollection<KeyValuePair<ActiveSaveEntry,CheckState>> ActiveSaves { get; }
            public ActiveSavesChangedEventArgs ()
            {
                ActiveSaves = new LinkedList<KeyValuePair<ActiveSaveEntry, CheckState>>();
            }
        }

        public class BackupSavesChangedEventArgs : EventArgs
        {
            public TreeNode[] Backups { get; set; }
            public int Count { get; set; }
        }

        private readonly static HashAlgorithm algo = HMACMD5.Create();   // Don't need SHA256 or better for this purpose, MD5 is faster

        private readonly StatusWriterDelegate statusWriter;
        private readonly DirectoryInfo activeSavesDirInfo;
        private DirectoryInfo backupsDirectory;
        private readonly ConcurrentDictionary<string,SaveFile> activeSaves;
        private readonly SortedDictionary<string,SortedSet<string>> backupsTree;
        private readonly SortedSet<string> checksummedBackups;
        private bool autoBackup;
        private FileSystemWatcher savesFolderWatcher;
        private string ignoreRestoredSave;
        public event EventHandler<ActiveSavesChangedEventArgs> ActiveSavesChanged;
        public event EventHandler<BackupSavesChangedEventArgs> BackupSavesChanged;


        private class SaveFile
        {
            /*
            internal enum BackedUp
            {
                UNKNOWN,
                YES,
                NO
            }
            */
            internal readonly FileInfo file;
            internal readonly string baseName;
            internal readonly DateTime lastWriteUtc;
            private string checksum;

            internal SaveFile( FileInfo f )
            {
                file = f;
                baseName = Path.GetFileNameWithoutExtension( file.Name );
                file.Refresh();
                lastWriteUtc = file.LastWriteTimeUtc;
                checksum = null;
            }

            public override string ToString()
            {
                return baseName;
            }

            internal bool calculateChecksum( HashAlgorithm algo )
            {
                if( checksum == null )
                {
                    try
                    {
                        // Create a fileStream for the file.
                        FileStream fileStream = file.Open( FileMode.Open );
                        // Be sure it's positioned to the beginning of the stream.
                        fileStream.Position = 0;
                        // Compute the hash of the fileStream.
                        byte[] hashValue = algo.ComputeHash( fileStream );

                        checksum = Encoding.UTF8.GetString( hashValue, 0, hashValue.Length );

                        // Close the file.
                        fileStream.Close();
                    }
                    catch( IOException e )
                    {
                        Console.Error.WriteLine( $"I/O Exception: {e.Message}" );
                        return false;
                    }
                    catch( UnauthorizedAccessException e )
                    {
                        Console.Error.WriteLine( $"Access Exception: {e.Message}" );
                        return false;
                    }
                }
                return true;
            }

            internal string getChecksum()
            {
                return checksum;
            }
        }

        private void addBackup( FileInfo file )
        {
            SaveFile backup = new SaveFile( file );

            backup.calculateChecksum( algo );
            checksummedBackups.Add( backup.getChecksum() );   // Need to check for dupes and remove newer ones here..?

            // Ensure tree has top level baseName key, and that the value set contains file's parent timestamped directory
            string baseNameDirectory = ( file.Directory ).Parent.Name;
            string timeDirectory = file.Directory.Name;

            SortedSet<string> timesDirectories;
            if( !backupsTree.ContainsKey( baseNameDirectory ) )
            {
                backupsTree[baseNameDirectory] = new SortedSet<string>();
            }
            timesDirectories = backupsTree[baseNameDirectory];

            if( !timesDirectories.Contains( timeDirectory ) )
            {
                timesDirectories.Add( timeDirectory );
            }
        }

        private static void copyFileTimes( string to, FileInfo from )
        {
            File.SetCreationTimeUtc( to, from.CreationTimeUtc );
            File.SetLastWriteTimeUtc( to, from.LastWriteTimeUtc );
            File.SetLastAccessTimeUtc( to, from.LastAccessTimeUtc );
        }


        internal BackupsManager( string savesDir, StatusWriterDelegate s )
        {
            statusWriter = s;

            if( !Directory.Exists( savesDir ) )
            {
                throw new ArgumentException( "指定的存档目录不存在。" );
            }

            activeSavesDirInfo = new DirectoryInfo( savesDir );
            activeSaves = new ConcurrentDictionary<string,SaveFile>();
            backupsTree = new SortedDictionary<string,SortedSet<string>>();
            checksummedBackups = new SortedSet<string>();
            autoBackup = false;
            ignoreRestoredSave = null;

            setupWatcher();
        }

        private void setupWatcher()
        {
            savesFolderWatcher = new FileSystemWatcher
            {
                InternalBufferSize = 64 * 1024,             // Max, 64KB
                Filter = TAB.CHECKS_FILTER,
                Path = activeSavesDirInfo.FullName,
                NotifyFilter = NotifyFilters.FileName       // For Created/Renamed/Deleted events
                             | NotifyFilters.LastWrite      // For Changed events
            };
            savesFolderWatcher.Created += savesFolderWatcher_OnChanged;
            savesFolderWatcher.Changed += savesFolderWatcher_OnChanged;
            savesFolderWatcher.Deleted += savesFolderWatcher_OnChanged;
            //savesFolderWatcher.Renamed += savesFolderWatcher_OnRenamed;
        }

        private void savesFolderWatcher_OnChanged( object sender, FileSystemEventArgs e )
        {
            //statusWriter( "Saves change (" + e.ChangeType + "）：\t" + e.FullPath );
            string baseName = Path.GetFileNameWithoutExtension( e.FullPath );

            //FileInfo checkInfo = new FileInfo( e.FullPath );
            FileInfo newSaveInfo = new FileInfo( Path.ChangeExtension( e.FullPath, TAB.SAVE_EXTENSION ) );
            SaveFile newSave;
            SaveFile oldSave;
            switch( e.ChangeType )
            {
                case WatcherChangeTypes.Created:
                    statusWriter( "检测到新存档：" + baseName );
                    newSave = new SaveFile( newSaveInfo );
                    newSave.calculateChecksum( algo );
                    if( !activeSaves.TryAdd( baseName, newSave ) )
                    {
                        statusWriter( "尝试为以下存档新建活动存档记录时发生冲突：" + baseName );
                    }
                    else
                    {
                        tryAutoBackup( newSave );
                    }
                    break;
                case WatcherChangeTypes.Deleted:
                    statusWriter( "检测到存档被删除：" + baseName );
                    if( !activeSaves.TryRemove( baseName, out oldSave ) )
                    {
                        statusWriter( "尝试移除以下存档的活动存档记录时发生冲突：" + baseName );
                    }
                    else
                    {
                        OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );
                    }
                    break;
                case WatcherChangeTypes.Changed:
                    if( activeSaves.TryGetValue( baseName, out oldSave ) )
                    {
                        // Check for actual changes first, to preserve potentially calculated checksums
                        newSaveInfo.Refresh();
                        if( oldSave.lastWriteUtc != newSaveInfo.LastWriteTimeUtc )
                        {
                            newSave = new SaveFile( newSaveInfo );
                            newSave.calculateChecksum( algo );
                            if( !activeSaves.TryUpdate( baseName, newSave, oldSave ) )
                            {
                                statusWriter( "尝试替换已有的活动存档记录时发生冲突：" + baseName );
                            }
                            else
                            {
                                tryAutoBackup( newSave );
                            }
                        }
                        else
                        {
                            Console.WriteLine( "Save change detected but ignored for: " + baseName );
                        }
                    }
                    break;
                default:
                    statusWriter( "检测到未处理的存档变更（" + e.ChangeType + "）：\t" + baseName );
                    break;
            }
        }

        private void tryAutoBackup( SaveFile save )
        {

            if( ignoreRestoredSave == save.baseName )
            {
                Console.WriteLine( "检测到存档被还原，跳过自动备份：" + save.baseName );
                ignoreRestoredSave = null;
            }
            else if( autoBackup )
            {
                if( tryBackup( save ) )
                {
                    statusWriter( "已自动备份：\t" + save.baseName );
                }
                else
                {
                    statusWriter( "自动备份失败：\t" + save.baseName );
                }
            }

            // We assume the active save is new and still needs to be signalled to interested parties anyway
            OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );
        }

        protected virtual void OnActiveSavesChanged( ActiveSavesChangedEventArgs e )
        {
            IOrderedEnumerable<SaveFile> currentSaves = activeSaves.Values.OrderByDescending( s => s.lastWriteUtc );
            foreach( var save in currentSaves )
            {
                if( isGameBackup( save.baseName ) )
                {
                    continue;       // The game's own backup copy is not a playable save; it is listed under its save in the backup tree
                }
                e.ActiveSaves.Add( new KeyValuePair<ActiveSaveEntry,CheckState>( new ActiveSaveEntry( save.baseName, save.lastWriteUtc ), isBackedUp( save ) ) );
            }
            ActiveSavesChanged?.Invoke( this, e );
        }

        protected virtual void OnBackupSavesChanged( BackupSavesChangedEventArgs e )
        {
            e.Backups = new TreeNode[backupsTree.Count];

            List<KeyValuePair<string,string>> backupsNamesToNewest = new List<KeyValuePair<string,string>>( backupsTree.Count );
            foreach( var saveSet in backupsTree )
            {
                backupsNamesToNewest.Add( new KeyValuePair<string,string>( saveSet.Key, saveSet.Value.Last() ) );   // Pair baseNames and newest timeDirs
            }
            backupsNamesToNewest.Sort( ( pair1, pair2 ) => pair2.Value.CompareTo( pair1.Value ) );                  // Sort by timeDirs

            int i = 0;
            foreach( var pair in backupsNamesToNewest )
            {
                string baseName = pair.Key;
                string nodeText = isGameBackup( baseName ) ? playableName( baseName ) + "（游戏自带备份）" : baseName;
                TreeNode baseNode = new TreeNode( nodeText ) { Name = baseName };
                e.Backups[i++] = baseNode;

                backupsTree.TryGetValue( baseName, out SortedSet<string> timeDirs );  // Not checking concurrency issues, but then again the nested SortedSets aren't thread-safe anyway...
                foreach( string time in timeDirs.Reverse() )
                {
                    baseNode.Nodes.Add( new TreeNode( formatBackupTime( time ) ) { Name = time } );
                }
                baseNode.Expand();
            }

            e.Count = checksummedBackups.Count();
            BackupSavesChanged?.Invoke( this, e );
        }

        internal void setAutoBackup( bool enabled )
        {
            autoBackup = enabled;
            statusWriter( "自动备份：" + ( enabled ? "已启用。" : "已禁用。" ) );
        }

        internal void startWatcher()
        {
            if( !savesFolderWatcher.EnableRaisingEvents )
            {
                statusWriter( "已开始监视《亿万僵尸》存档目录。"/*: " + savesFolderWatcher.Path*/ );
                savesFolderWatcher.EnableRaisingEvents = true;
            }
        }

        internal void stopWatcher()
        {
            if( savesFolderWatcher.EnableRaisingEvents )
            {
                savesFolderWatcher.EnableRaisingEvents = false;
                statusWriter( "已停止监视《亿万僵尸》存档目录。" );
            }
        }
            
        public void Dispose()
        {
            savesFolderWatcher.Dispose();
        }

        internal bool setBackupsDirectory( BackgroundWorker worker, DoWorkEventArgs e )
        {
            string backupsDir = (string) e.Argument;

            if( !Directory.Exists( backupsDir ) )
            {
                try
                {
                    Directory.CreateDirectory( backupsDir );
                    statusWriter( "已创建备份目录。" );
                }
                catch( Exception ex )
                {
                    throw new ArgumentException( "指定的备份目录不存在，且无法创建。", ex );
                }
            }
            backupsDirectory = new DirectoryInfo( backupsDir );

            int backupsCount = backupsDirectory.GetFiles( TAB.SAVES_FILTER, SearchOption.AllDirectories ).Length;
            statusWriter( "正在计算 " + backupsCount + " 个备份的校验和。" );
            checksummedBackups.Clear();
            int i = 0;

            var baseNameDirectories = backupsDirectory.GetDirectories();
            foreach( var baseNameDirectory in baseNameDirectories )
            {
                foreach( var timeDirectory in baseNameDirectory.GetDirectories()/*.OrderByDescending( d => d.LastWriteTimeUtc )*/ )
                {
                    var saveFiles = timeDirectory.GetFiles( TAB.SAVES_FILTER );
                    if( saveFiles.Length != 1 )
                    {
                        statusWriter( "以下位置中的备份存档数量异常：" + timeDirectory.FullName );
                    }
                    else
                    {
                        addBackup( saveFiles[0] );
                        i += 100;
                        worker.ReportProgress( i / backupsCount );
                    }
                }
            }

            OnBackupSavesChanged( new BackupSavesChangedEventArgs() );

            return true;
        }

        internal string getBackupsDirectory()
        {
            if( backupsDirectory == null )
            {
                throw new InvalidOperationException( "尚未设置备份目录。" );
            }
            return backupsDirectory.FullName;
        }

        internal void loadActiveSaves()
        {
            FileInfo[] newActiveSavesInfo = activeSavesDirInfo.GetFiles( TAB.SAVES_FILTER );
            if( !newActiveSavesInfo.Any() )
            {
                statusWriter( "未找到活动存档。" );
                activeSaves.Clear();
                OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );
                return;
            }

            // Make a new dictionary, carry over existing ActiveSaveFiles that haven't been modified because they might have checksums, add new ones without (and remove references to saves no longer active?)

            IDictionary<string,SaveFile> newActiveSaves = new SortedDictionary<string,SaveFile>();
            foreach( FileInfo newSaveInfo in newActiveSavesInfo )
            {
                string baseName = Path.GetFileNameWithoutExtension( newSaveInfo.Name );
                if( activeSaves.ContainsKey( baseName ) )
                {
                    if( !activeSaves.TryGetValue( baseName, out SaveFile oldSave ) )
                    {
                        statusWriter( "尝试比对已有的活动存档记录时发生冲突：" + baseName );
                        // It already just got deleted? So don't try add it now?
                    }
                    else
                    {
                        // Check for actual changes first, to preserve potentially calculated checksums
                        newSaveInfo.Refresh();
                        if( oldSave.lastWriteUtc == newSaveInfo.LastWriteTimeUtc )
                        {
                            newActiveSaves.Add( baseName, oldSave );
                        }
                        else
                        {
                            newActiveSaves.Add( baseName, new SaveFile( newSaveInfo ) );
                        }
                    }
                }
                else
                {
                    newActiveSaves.Add( baseName, new SaveFile( newSaveInfo ) );
                }
            }

            activeSaves.Clear();
            foreach( var entry in newActiveSaves )
            {
                if( !activeSaves.TryAdd( entry.Key, entry.Value ) )
                {
                    statusWriter( "尝试为以下存档新建活动存档记录时发生冲突：" + entry.Key );
                    // Already just been added? So don't try to add it now?
                }
            }
            OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );
        }

        internal bool calculateActiveChecksums( BackgroundWorker worker )
        {
            int savesCount = activeSaves.Count;
            statusWriter( "正在计算 " + savesCount + " 个活动存档的校验和。" );

            bool anyIssues = false;

            int i = 0;
            foreach( SaveFile save in activeSaves.Values )
            {
                anyIssues &= !save.calculateChecksum( algo );
                //OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );    // Crushingly inefficient

                i += 100;
                worker.ReportProgress( Math.Min( i / savesCount, 100 ) );       // In case extra active saves were added, we mustn't report over 100%
            }
            OnActiveSavesChanged( new ActiveSavesChangedEventArgs() );

            return !anyIssues;
        }

        internal CheckState backupActiveSave( string baseName )
        {
            if( !activeSaves.TryGetValue( baseName, out SaveFile save ) )
            {
                throw new ArgumentException( "活动存档文件名无效。" );
            }

            if( save.getChecksum() == null )
            {
                throw new InvalidOperationException( "该存档尚未计算校验和，无法与备份文件比对。" );
            }

            if( tryBackup( save ) )
            {
                statusWriter( "已备份：\t\t\t" + save.baseName );
            }
            else
            {
                statusWriter( "备份失败：\t\t" + save.baseName );
            }

            return isBackedUp( save );
        }

        private bool tryBackup( SaveFile save )
        {
            try
            {
                string backupNameDir = Path.Combine( backupsDirectory.FullName, save.baseName );
                string backupTimeDir = Path.Combine( backupNameDir, save.lastWriteUtc.ToString( LAST_WRITE_UTC_FORMAT ) );     // Not Refresh()'d file.lastWriteTimeUtc?

                string saveFileBackupPath = Path.Combine( backupTimeDir, save.baseName + TAB.SAVE_EXTENSION );
                string checkFileBackupPath = Path.Combine( backupTimeDir, save.baseName + TAB.CHECK_EXTENSION );
                if( File.Exists( saveFileBackupPath ) || File.Exists( checkFileBackupPath ) )
                {
                    statusWriter( "同名且最后修改时间相同的备份已存在：" + save.file.FullName );
                    return false;
                }

                if( !Directory.Exists( backupTimeDir ) )
                {
                    try
                    {
                        Directory.CreateDirectory( backupTimeDir );
                    }
                    catch( Exception e )
                    {
                        Console.Error.WriteLine( e.Message );
                        statusWriter( "创建备份目录时出错：" + backupTimeDir );
                        return false;
                    }
                }

                //statusWriter( "Copying: " + saveFileBackupPath );
                File.Copy( save.file.FullName, saveFileBackupPath );
                // Also copy over timestamps
                copyFileTimes( saveFileBackupPath, save.file );

                addBackup( new FileInfo( saveFileBackupPath ) );

                string checkFileActivePath = Path.Combine( save.file.DirectoryName, save.baseName + TAB.CHECK_EXTENSION );
                if( !File.Exists( checkFileActivePath ) )
                {
                    statusWriter( "校验文件不存在：" + checkFileActivePath );
                    return false;
                }
                //statusWriter( "Copying: " + checkFileBackupPath );
                File.Copy( checkFileActivePath, checkFileBackupPath );
                // Also copy over timestamps
                copyFileTimes( checkFileBackupPath, new FileInfo( checkFileActivePath ) );
                // No tree node for check files

                OnBackupSavesChanged( new BackupSavesChangedEventArgs() );

                return true;
            }
            catch( Exception e )
            {
                Console.Error.WriteLine( e.Message );
                return false;
            }
        }

        private CheckState isBackedUp( SaveFile save )
        {
            CheckState checkState;

            string checksum = save.getChecksum();
            if( checksum == null )
            {
                checkState = CheckState.Indeterminate;
            }
            else if( checksummedBackups.Contains( checksum ) )
            {
                checkState = CheckState.Checked;
            }
            else
            {
                checkState = CheckState.Unchecked;
            }

            return checkState;
        }


        internal bool restoreBackup( string baseName, string timeDir )
        {
            string backupPathWithoutExtension = Path.Combine( Path.Combine( Path.Combine( backupsDirectory.FullName, baseName ), timeDir ), baseName );
            string backupSavePath = Path.ChangeExtension( backupPathWithoutExtension, TAB.SAVE_EXTENSION );
            string backupCheckPath = Path.ChangeExtension( backupPathWithoutExtension, TAB.CHECK_EXTENSION );
            return restoreFilePair( backupSavePath, backupCheckPath, playableName( baseName ) );
        }

        internal bool restorePoint( string baseName, RestorePoint point )
        {
            if( point.backupDir != null )
            {
                return restoreBackup( baseName, point.backupDir );
            }

            // The game keeps the previous version of a save as "<name>_Backup"; write it back over the playable save
            string targetBaseName = playableName( baseName );
            string gameBackupSavePath = Path.Combine( activeSavesDirInfo.FullName, targetBaseName + GAME_BACKUP_SUFFIX + TAB.SAVE_EXTENSION );
            string gameBackupCheckPath = Path.Combine( activeSavesDirInfo.FullName, targetBaseName + GAME_BACKUP_SUFFIX + TAB.CHECK_EXTENSION );
            return restoreFilePair( gameBackupSavePath, gameBackupCheckPath, targetBaseName );
        }

        /// <summary>Description of what "restore one version back" would use, without restoring anything.</summary>
        internal string newestRestorePointDisplay( string baseName )
        {
            RestorePoint? point = newestRestorePoint( baseName );
            return point.HasValue ? point.Value.display : null;
        }

        private bool restoreFilePair( string sourceSavePath, string sourceCheckPath, string targetBaseName )
        {
            try
            {
                if( !File.Exists( sourceSavePath ) )
                {
                    statusWriter( "未找到备份存档文件：" + sourceSavePath );
                    return false;
                }
                if( !File.Exists( sourceCheckPath ) )
                {
                    statusWriter( "未找到备份校验文件：" + sourceCheckPath );
                    return false;
                }

                string restoreSavePath = Path.Combine( activeSavesDirInfo.FullName, targetBaseName + TAB.SAVE_EXTENSION );
                if( File.Exists( restoreSavePath ) )
                {
                    Console.WriteLine( "正在覆盖已有的存档文件：" + restoreSavePath );
                }
                File.Copy( sourceSavePath, restoreSavePath, true );
                // Also copy over timestamps
                copyFileTimes( restoreSavePath, new FileInfo( sourceSavePath ) );

                // Flag for autobackup to ignore this change we're about to make, so as to not try to back it up to the existing path
                if( autoBackup )
                {
                    ignoreRestoredSave = targetBaseName;
                }

                string restoreCheckPath = Path.Combine( activeSavesDirInfo.FullName, targetBaseName + TAB.CHECK_EXTENSION );
                if( File.Exists( restoreCheckPath ) )
                {
                    Console.WriteLine( "正在覆盖已有的校验文件：" + restoreCheckPath );
                }
                File.Copy( sourceCheckPath, restoreCheckPath, true );
                // Also copy over timestamps
                copyFileTimes( restoreCheckPath, new FileInfo( sourceCheckPath ) );
            }
            catch( Exception e )
            {
                Console.Error.WriteLine( e.Message );
                return false;
            }

            return true;
        }


        internal string latestActiveSaveName()
        {
            return activeSaves.Values.Where( s => !isGameBackup( s.baseName ) ).OrderByDescending( s => s.lastWriteUtc ).Select( s => s.baseName ).FirstOrDefault();
        }

        internal static DateTime parseBackupTime( string timeDir )
        {
            DateTime utc;
            if( DateTime.TryParseExact( timeDir, LAST_WRITE_UTC_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc ) )
            {
                return utc;
            }
            return DateTime.MinValue;
        }

        internal static string formatBackupTime( string timeDir )
        {
            DateTime utc = parseBackupTime( timeDir );
            return utc == DateTime.MinValue ? timeDir : formatBeijingLong( utc );
        }

        internal struct RestorePoint
        {
            internal string display;        // Beijing time (plus a note when it comes from the game's own backup)
            internal DateTime utc;          // For ordering candidates
            internal string backupDir;      // A TABSAT backup version directory, or null for the game's own "_Backup" pair
        }

        /// <summary>
        /// The newest state of a save that differs from what is on disk now:
        /// the newer of the newest TABSAT backup version and the game's own save "&lt;name&gt;_Backup".
        /// </summary>
        internal RestorePoint? newestRestorePoint( string baseName )
        {
            string targetBaseName = playableName( baseName );
            if( backupsDirectory == null || !activeSaves.TryGetValue( targetBaseName, out SaveFile save ) || !save.calculateChecksum( algo ) )
            {
                return null;
            }
            string activeChecksum = save.getChecksum();

            RestorePoint? best = null;

            DirectoryInfo nameDirectory = new DirectoryInfo( Path.Combine( backupsDirectory.FullName, targetBaseName ) );
            if( nameDirectory.Exists )
            {
                foreach( DirectoryInfo timeDirectory in nameDirectory.GetDirectories().OrderByDescending( d => d.Name ) )
                {
                    string backupSavePath = Path.Combine( timeDirectory.FullName, targetBaseName + TAB.SAVE_EXTENSION );
                    if( !File.Exists( backupSavePath ) )
                    {
                        continue;
                    }
                    SaveFile candidate = new SaveFile( new FileInfo( backupSavePath ) );
                    if( !candidate.calculateChecksum( algo ) || candidate.getChecksum() == activeChecksum )
                    {
                        continue;       // Identical to the current state, so not a step back
                    }
                    best = new RestorePoint
                    {
                        display = formatBackupTime( timeDirectory.Name ),
                        utc = parseBackupTime( timeDirectory.Name ),
                        backupDir = timeDirectory.Name
                    };
                    break;
                }
            }

            string gameBackupSavePath = Path.Combine( activeSavesDirInfo.FullName, targetBaseName + GAME_BACKUP_SUFFIX + TAB.SAVE_EXTENSION );
            if( File.Exists( gameBackupSavePath ) )
            {
                FileInfo gameBackupInfo = new FileInfo( gameBackupSavePath );
                SaveFile candidate = new SaveFile( gameBackupInfo );
                if( candidate.calculateChecksum( algo ) && candidate.getChecksum() != activeChecksum )
                {
                    RestorePoint point = new RestorePoint
                    {
                        display = formatBeijingLong( gameBackupInfo.LastWriteTimeUtc ) + "（游戏自带备份）",
                        utc = gameBackupInfo.LastWriteTimeUtc,
                        backupDir = null
                    };
                    if( !best.HasValue || point.utc > best.Value.utc )
                    {
                        best = point;
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Snapshot every active save that has no identical backup yet, giving an immediate restore point
        /// for saves that changed while TABSAT was not running.
        /// </summary>
        internal int backupUnbackedSaves()
        {
            int backedUp = 0;
            foreach( SaveFile save in activeSaves.Values )
            {
                if( isGameBackup( save.baseName ) )
                {
                    continue;           // The game's own backup copy is shown under its save in the backup tree instead
                }
                if( isBackedUp( save ) == CheckState.Unchecked && tryBackup( save ) )
                {
                    backedUp++;
                }
            }
            return backedUp;
        }

    }
}
