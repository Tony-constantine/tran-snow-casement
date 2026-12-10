using System;
using System.Threading;

namespace TranSnowCasement.Services
{
    public sealed class SingleInstanceCoordinator : IDisposable
    {
        private const string DefaultInstanceId = "TranSnowCasement.Desktop";

        private readonly string _mutexName;
        private readonly string _activationEventName;
        private Mutex? _mutex;
        private bool _ownsMutex;
        private EventWaitHandle? _activationEvent;
        private RegisteredWaitHandle? _activationRegistration;
        private bool _disposed;

        public SingleInstanceCoordinator()
            : this(DefaultInstanceId)
        {
        }

        public SingleInstanceCoordinator(string instanceId)
        {
            if (string.IsNullOrWhiteSpace(instanceId))
            {
                throw new ArgumentException("Instance id cannot be empty.", nameof(instanceId));
            }

            _mutexName = $@"Local\{instanceId}.SingleInstance";
            _activationEventName = $@"Local\{instanceId}.Activate";
        }

        public bool TryAcquirePrimaryInstance()
        {
            ThrowIfDisposed();

            if (_mutex != null)
            {
                return _ownsMutex;
            }

            _mutex = new Mutex(initiallyOwned: true, _mutexName, out _ownsMutex);
            if (!_ownsMutex)
            {
                _mutex.Dispose();
                _mutex = null;
            }

            return _ownsMutex;
        }

        public void StartActivationListener(Action onActivationRequested)
        {
            ThrowIfDisposed();

            if (!_ownsMutex)
            {
                throw new InvalidOperationException("Only the primary instance can listen for activation requests.");
            }

            if (_activationRegistration != null)
            {
                return;
            }

            _activationEvent = new EventWaitHandle(
                initialState: false,
                mode: EventResetMode.AutoReset,
                name: _activationEventName);

            _activationRegistration = ThreadPool.RegisterWaitForSingleObject(
                _activationEvent,
                (_, timedOut) =>
                {
                    if (!timedOut)
                    {
                        onActivationRequested();
                    }
                },
                state: null,
                millisecondsTimeOutInterval: -1,
                executeOnlyOnce: false);
        }

        public bool RequestActivation()
        {
            ThrowIfDisposed();

            try
            {
                using var activationEvent = EventWaitHandle.OpenExisting(_activationEventName);
                return activationEvent.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _activationRegistration?.Unregister(null);
            _activationRegistration = null;
            _activationEvent?.Dispose();
            _activationEvent = null;

            if (_ownsMutex)
            {
                try
                {
                    _mutex?.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }

            _mutex?.Dispose();
            _mutex = null;
            _ownsMutex = false;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(SingleInstanceCoordinator));
            }
        }
    }
}
