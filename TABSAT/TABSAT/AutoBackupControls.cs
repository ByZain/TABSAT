using System;
using System.ComponentModel;
using System.Windows.Forms;
using static TABSAT.MainWindow;

namespace TABSAT
{
    internal partial class AutoBackupControls : UserControl
    {
        /*
         *  Upon first switching to tab page containing this control:
         *  If the backups directory doesn't exist, create it
         *  Process as though choosing a backups directory
         *  Start the saves directory watcher.
         *  
         *  Upon user choosing different backups directory:
         *  checksum all backups
         *  recalculate which active saves have backups
         *  
         *  Upon saves watcher notification:
         *  Review if _Backup generation by the game is via Rename("move") or Created + Deleted...
         *  
         *  For deletions, remove item from active saves list
         *  
         *  For renames, just update name in active saves list?
         *  
         *  For creations, once the check file exists, assume the save file writing is done?
         *  Then add new active save to list, checksum, check for backup?
         *  
         *  For changes, re-checksum active save & check for backup
         */

        private readonly StatusWriterDelegate statusWriter;
        private readonly BackupsManager backupsManager;

        public AutoBackupControls( string savesDirectory, StatusWriterDelegate sW )
        {
            InitializeComponent();

            savesCheckedListBox.ItemCheck += savesCheckedListBox_ItemCheck;

            statusWriter = sW;
            backupsManager = new BackupsManager( savesDirectory, statusWriter );
        }

        private void autoBackupCheckBox_CheckedChanged( object sender, EventArgs e )
        {
            backupsManager.setAutoBackup( autoBackupCheckBox.Checked );
            Settings.AutoBackup = autoBackupCheckBox.Checked;
            Settings.save();
        }

        private void backupFolderChooseButton_Click( object sender, EventArgs e )
        {
            if( backupsFolderBrowserDialog.ShowDialog() == DialogResult.OK )
            {
                disableControls();

                changeBackupsDirectory( backupsFolderBrowserDialog.SelectedPath );

                Settings.BackupsDirectory = backupsFolderBrowserDialog.SelectedPath;
                Settings.save();
            }
        }

        private void savesCheckedListBox_ItemCheck( object sender, ItemCheckEventArgs e )
        {
            // We need to ignore user-generated check change clicks, but allow check changes when the control is user-disabled
            if( ( (Control) sender ).Enabled )
            {
                e.NewValue = e.CurrentValue;
            }
        }

        private static string activeSaveName( object item )
        {
            if( item == null )
            {
                return null;
            }
            BackupsManager.ActiveSaveEntry entry = item as BackupsManager.ActiveSaveEntry;
            return entry != null ? entry.Name : item.ToString();
        }

        private void savesCheckedListBox_SelectedIndexChanged( object sender, EventArgs e )
        {
            int i = savesCheckedListBox.SelectedIndex;
            backupButton.Enabled = false;
            if( i != -1 )
            {
                if( savesCheckedListBox.GetItemCheckState( i ) == CheckState.Unchecked )
                {
                    backupButton.Enabled = true;
                }
                else if( savesCheckedListBox.GetItemCheckState( i ) == CheckState.Checked )
                {
                    TreeNode[] backupNodes = backupsTreeView.Nodes.Find( activeSaveName( savesCheckedListBox.SelectedItem ), false );
                    if( backupNodes.Length > 0 )
                    {
                        TreeNode backupNode = backupNodes[0];
                        backupNode.EnsureVisible();
                    }
                }
            }
        }

        private void backupButton_Click( object sender, EventArgs e )
        {
            disableControls();

            int i = savesCheckedListBox.SelectedIndex;
            if( i == -1 )
            {
                return;
            }
            //statusWriter( "SelectedIndex: " + i );
            string baseName = activeSaveName( savesCheckedListBox.SelectedItem );
            CheckState c = backupsManager.backupActiveSave( baseName );

            //backupsManager.tryDisplayBackupNode( baseName );    // Seems to cause unpredictable TreeNode selection, which drives possible CheckedListBox paired selection/scrolling

            // tryDisplayBackupNode() doesn't fire ActiveSavesChanged event, but we can update the item directly
            savesCheckedListBox.Enabled = false;    // Temporarily enable ItemCheck events to take effect
            savesCheckedListBox.SetItemCheckState( i, c );
            savesCheckedListBox.Enabled = true;

            savesCheckedListBox.SelectedIndex = -1; // Deselect the item

            enableControls();
        }

        internal void stopWatcher()
        {
            backupsManager.setAutoBackup( false );

            backupsManager.stopWatcher();
        }

        private void backupsTreeView_AfterSelect( object sender, TreeViewEventArgs e )
        {
            TreeNode backupNode = backupsTreeView.SelectedNode;
            restoreButton.Enabled = backupNode != null && backupNode.Level == 1;
            
            // We can try make visible a paired ActiveSave item in the ListBox
            string baseName;
            switch( backupNode.Level )
            {
                case 0:
                    baseName = backupNode.Name;
                    break;
                case 1:
                    baseName = backupNode.Parent.Name;
                    break;
                default:
                    baseName = null;
                    break;
            }
            if( baseName != null )
            {
                for( int i = 0; i < savesCheckedListBox.Items.Count; i++ )
                {
                    var item = savesCheckedListBox.Items[i];
                    if( activeSaveName( item ) == baseName )
                    {
                        savesCheckedListBox.TopIndex = i;
                        break;
                    }
                }
            }
        }

        private void restoreButton_Click( object sender, EventArgs e )
        {
            disableControls();

            if( backupsTreeView.SelectedNode == null )
            {
                Console.Error.WriteLine( "Restore button should not have been enabled." );
                return;
            }

            TreeNode backupNode = backupsTreeView.SelectedNode;
            string baseName = backupNode.Parent.Name;
            string targetName = BackupsManager.playableName( baseName );

            if( targetName != baseName )
            {
                // A version of the game's own "<name>_Backup" pair: restoring it overwrites the playable save
                DialogResult confirm = MessageBox.Show( "「" + targetName + "」的这个版本来自游戏自带的备份（" + backupNode.Text + "）。\r\n还原会用它覆盖存档「" + targetName + "」，继续吗？",
                    "还原备份", MessageBoxButtons.OKCancel, MessageBoxIcon.Question );
                if( confirm != DialogResult.OK )
                {
                    enableControls();
                    return;
                }

                // Keep the state we are about to overwrite, so this restore is reversible too
                try
                {
                    backupsManager.backupActiveSave( targetName );
                }
                catch( Exception ex )
                {
                    statusWriter( "还原前备份当前状态失败：" + ex.Message );
                }
            }

            if( backupsManager.restoreBackup( baseName, backupNode.Name ) )
            {
                statusWriter( "已成功还原，来自：\t\\" + backupNode.FullPath + "\\" + ( targetName != baseName ? "  →  " + targetName : "" ) );
            }
            else
            {
                statusWriter( "还原失败，来自：\t\t\\" + backupNode.FullPath + "\\" );
            }

            enableControls();
        }

        private void quickRestoreButton_Click( object sender, EventArgs e )
        {
            string baseName = activeSaveName( savesCheckedListBox.SelectedItem ) ?? backupsManager.latestActiveSaveName();
            if( baseName == null )
            {
                MessageBox.Show( "没有找到活动存档。\r\n请确认游戏存档目录存在。", "快速回档", MessageBoxButtons.OK, MessageBoxIcon.Information );
                return;
            }

            BackupsManager.RestorePoint? point = backupsManager.newestRestorePoint( baseName );
            if( !point.HasValue )
            {
                MessageBox.Show( "存档「" + baseName + "」没有可用的历史版本。\r\n\r\n游戏里每次存档时 TABSAT 会自动留一份（需要保持运行），游戏本身也保留上一版；两者都还没有时无法回档。",
                    "快速回档", MessageBoxButtons.OK, MessageBoxIcon.Information );
                return;
            }

            string targetName = BackupsManager.playableName( baseName );
            string pointText = point.Value.display;
            DialogResult answer = MessageBox.Show( "将把存档「" + targetName + "」回档到 " + pointText + " 的版本。\r\n回档前会先备份当前状态，之后可以再切回来。\r\n\r\n回档后请重启游戏，再载入这个存档。\r\n\r\n继续吗？",
                "快速回档", MessageBoxButtons.OKCancel, MessageBoxIcon.Question );
            if( answer != DialogResult.OK )
            {
                return;
            }

            disableControls();

            // Keep the current state as another version so the rollback itself is reversible
            try
            {
                backupsManager.backupActiveSave( targetName );
            }
            catch( Exception ex )
            {
                statusWriter( "回档前备份当前状态失败：" + ex.Message );
            }

            if( backupsManager.restorePoint( baseName, point.Value ) )
            {
                statusWriter( "已快速回档：\t" + targetName + " -> " + pointText );
                MessageBox.Show( "已回档到 " + pointText + " 的版本。\r\n\r\n请重启游戏后再载入该存档。", "快速回档", MessageBoxButtons.OK, MessageBoxIcon.Information );
            }
            else
            {
                MessageBox.Show( "回档失败，详见下方日志。", "快速回档", MessageBoxButtons.OK, MessageBoxIcon.Warning );
            }

            enableControls();
        }

        private void AutoBackupControls_Load( object sender, EventArgs e )
        {
            backupsManager.ActiveSavesChanged += refreshActiveSaves;
            backupsManager.BackupSavesChanged += refreshBackupSaves;

            backupsManager.loadActiveSaves();

            // Restore the persisted preference so the user does not have to tick auto backup again every session
            autoBackupCheckBox.Checked = Settings.AutoBackup;

            changeBackupsDirectory( Settings.BackupsDirectory ?? BackupsManager.DEFAULT_BACKUP_DIRECTORY );
        }

        public void refreshActiveSaves( object sender, BackupsManager.ActiveSavesChangedEventArgs e )
        {
            if( savesCheckedListBox.InvokeRequired )
            {
                savesCheckedListBox.BeginInvoke( new Action( () => refreshActiveSaves( sender, e ) ) );
            }
            else
            {
                savesCheckedListBox.Enabled = false;    // Temporarily allow ItemCheck events to take effect

                savesCheckedListBox.Items.Clear();
                savesCheckedListBox.SuspendLayout();
                foreach( var entry in e.ActiveSaves )
                {
                    savesCheckedListBox.Items.Add( entry.Key, entry.Value );
                }
                savesCheckedListBox.ResumeLayout();

                savesGroupBox.Text = "活动存档：" + savesCheckedListBox.Items.Count + "（北京时间）";
                savesCheckedListBox.Enabled = true;
            }
        }

        private void refreshBackupSaves( object sender, BackupsManager.BackupSavesChangedEventArgs e )
        {
            if( backupsTreeView.InvokeRequired )
            {
                backupsTreeView.BeginInvoke( new Action( () => refreshBackupSaves( sender, e ) ) );
            }
            else
            {
                backupsTreeView.Enabled = false;

                backupsTreeView.BeginUpdate();
                backupsTreeView.Nodes.Clear();
                backupsTreeView.Nodes.AddRange( e.Backups );
                backupsTreeView.EndUpdate();

                backupsGroupBox.Text = "备份存档：" + e.Count + "（北京时间）";
                backupsTreeView.Enabled = true;
            }
        }

        private void changeBackupsDirectory( string backupsDir )
        {
            disableControls();

            progressBar.Value = 0;

            autoBackupsBackgroundWorker = new BackgroundWorker();
            autoBackupsBackgroundWorker.WorkerReportsProgress = true;

            autoBackupsBackgroundWorker.DoWork += new DoWorkEventHandler( CalculateBackupsChecksums_DoWork );
            autoBackupsBackgroundWorker.ProgressChanged += new ProgressChangedEventHandler( CalculateChecksums_ProgressChanged );
            autoBackupsBackgroundWorker.RunWorkerCompleted += new RunWorkerCompletedEventHandler( CalculateBackupsChecksums_RunWorkerCompleted );
            autoBackupsBackgroundWorker.RunWorkerAsync( backupsDir );
        }

        private void disableControls()
        {
            backupFolderGroupBox.Enabled = false;
            backupButton.Enabled = false;
            restoreButton.Enabled = false;
        }

        private void enableControls()
        {
            backupFolderGroupBox.Enabled = true;
            TreeNode backupNode = backupsTreeView.SelectedNode;
            restoreButton.Enabled = backupNode != null && backupNode.Level == 1;
        }

        private void CalculateBackupsChecksums_DoWork( object sender, DoWorkEventArgs e )
        {
            e.Result = backupsManager.setBackupsDirectory( sender as BackgroundWorker, e );
        }

        private void CalculateChecksums_ProgressChanged( object sender, ProgressChangedEventArgs e )
        {
            //statusWriter( "  " + e.ProgressPercentage + "% " );
            progressBar.Value = e.ProgressPercentage;
        }

        private void CalculateBackupsChecksums_RunWorkerCompleted( object sender, RunWorkerCompletedEventArgs e )
        {
            if( e.Error != null )
            {
                statusWriter( "计算备份校验和时出错：" + Environment.NewLine + e.Error.Message );
            }
            progressBar.Value = 0;

            backupsFolderBrowserDialog.SelectedPath = backupsManager.getBackupsDirectory();
            backupsDirectoryTextBox.Text = backupsFolderBrowserDialog.SelectedPath;

            autoBackupsBackgroundWorker = new BackgroundWorker();
            autoBackupsBackgroundWorker.WorkerReportsProgress = true;

            autoBackupsBackgroundWorker.DoWork += new DoWorkEventHandler( CalculateActiveChecksums_DoWork );
            autoBackupsBackgroundWorker.ProgressChanged += new ProgressChangedEventHandler( CalculateChecksums_ProgressChanged );
            autoBackupsBackgroundWorker.RunWorkerCompleted += new RunWorkerCompletedEventHandler( CalculateActiveChecksums_RunWorkerCompleted );
            autoBackupsBackgroundWorker.RunWorkerAsync();
        }

        private void CalculateActiveChecksums_DoWork( object sender, DoWorkEventArgs e )
        {
            e.Result = backupsManager.calculateActiveChecksums( sender as BackgroundWorker );
        }

        private void CalculateActiveChecksums_RunWorkerCompleted( object sender, RunWorkerCompletedEventArgs e )
        {
            if( e.Error != null )
            {
                statusWriter( "计算活动存档校验和时出错：" + Environment.NewLine + e.Error.Message );
            }
            progressBar.Value = 0;

            backupFolderChooseButton.Enabled = true;

            enableControls();

            backupsManager.startWatcher();

            if( autoBackupCheckBox.Checked )
            {
                // Give every save that changed while TABSAT was not running an immediate restore point
                int snapshots = backupsManager.backupUnbackedSaves();
                if( snapshots > 0 )
                {
                    statusWriter( "已为 " + snapshots + " 个存档生成回档点。" );
                }
            }
        }
    }
}
