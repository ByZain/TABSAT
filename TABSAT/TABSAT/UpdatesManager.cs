using Octokit;
using System;
using System.Threading.Tasks;
using static TABSAT.MainWindow;

namespace TABSAT
{
    class UpdatesManager
    {
        private const string USER_AGENT = "TABSAT";
        private const string GITHUB_USER = "DaneelTrevize";
        private const string GITHUB_REPO = "TABSAT";

        private readonly StatusWriterDelegate statusWriter;
        private readonly string lastKnownMasterTag = Properties.Resources.masterTag;      // Value captured at build time, thus always lags behind latest tagged build

        internal UpdatesManager( StatusWriterDelegate s )
        {
            statusWriter = s;

            checkUpdates();
        }

        private async void checkUpdates()
        {
            System.Collections.Generic.IReadOnlyList<Release> releases = null;
            try
            {
                releases = await Task.Run( () => {
                    var client = new GitHubClient( new ProductHeaderValue( USER_AGENT ) );
                    return client.Repository.Release.GetAll( GITHUB_USER, GITHUB_REPO );
                } );
            }
            catch( ApiException ae )
            {
                statusWriter( "检查 TABSAT 更新时出错，详情请见 https://www.githubstatus.com/ 。" );
                Console.Error.WriteLine( "Update checking error:" + Environment.NewLine + ae.Message );
                return;
            }

            if( releases.Count < 2 )
            {
                statusWriter( "找到的发布版本数量异常地少。" );
                return;
            }
            
            var latest = releases[0];
            if( latest.TagName.Equals( lastKnownMasterTag ) )
            {
                statusWriter( "你似乎正在运行无版本号的 TABSAT 开发版 > v" + lastKnownMasterTag );
                return;
            }

            var previous = releases[1];
            if( previous.TagName.Equals( lastKnownMasterTag ) )
            {
                statusWriter( "你正在运行最新发布版：TABSAT v" + latest.TagName );
            }
            else
            {
                statusWriter( "有新版本可用：TABSAT v" + latest.TagName );
            }
        }
    }
}
