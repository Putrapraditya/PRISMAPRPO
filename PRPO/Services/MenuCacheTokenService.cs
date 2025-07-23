using Microsoft.Extensions.Primitives;
using System.Threading;

namespace PRPO.Services
{
    public class MenuCacheTokenService
    {
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

        public IChangeToken GetChangeToken()
        {
            return new CancellationChangeToken(_cancellationTokenSource.Token);
        }

        public void InvalidateMenuCache()
        {
            // Cancel the old token and create a new one
            _cancellationTokenSource.Cancel();
            _cancellationTokenSource = new CancellationTokenSource();
        }
    }
}
