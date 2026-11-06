using System;
using System.Collections;
using System.Reflection;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// The one place Pickle drives a step's or hook's coroutine and invokes its method. Everything that runs user
    /// code (<see cref="ScenarioRunner"/>, <see cref="HookRegistry"/>, the built-in Eventually step) goes through
    /// here, so failures are caught, unwrapped and reported the same way everywhere, and an enumerator that is
    /// abandoned part-way is always disposed.
    /// </summary>
    internal static class CoroutinePump
    {
        /// <summary>
        /// Yields every value <paramref name="inner"/> produces until it finishes. If advancing it throws, the
        /// (unwrapped) exception is handed to <paramref name="onFailure"/> and pumping stops; nothing propagates.
        /// <paramref name="inner"/> is disposed when pumping ends for any reason, including the returned
        /// enumerator itself being disposed early.
        /// </summary>
        public static IEnumerator Pump(IEnumerator inner, Action<Exception> onFailure)
        {
            try
            {
                while (true)
                {
                    bool moved;
                    object current = null;
                    Exception failure = null;
                    try
                    {
                        moved = inner.MoveNext();
                        if (moved)
                            current = inner.Current;
                    }
                    catch (Exception e)
                    {
                        moved = false;
                        failure = Unwrap(e);
                    }

                    if (failure != null)
                    {
                        onFailure(failure);
                        yield break;
                    }

                    if (!moved)
                        yield break;

                    yield return current;
                }
            }
            finally
            {
                (inner as IDisposable)?.Dispose();
            }
        }

        /// <summary>
        /// Advances <paramref name="routine"/> to completion without waiting for frames, for cleanup paths that
        /// cannot yield. Exceptions propagate (unwrapped). The routine is always disposed.
        /// </summary>
        public static void RunSynchronously(IEnumerator routine)
        {
            try
            {
                while (routine.MoveNext()) { }
            }
            finally
            {
                (routine as IDisposable)?.Dispose();
            }
        }

        /// <summary>
        /// Invokes <paramref name="method"/> on <paramref name="instance"/>. A failure inside the method surfaces as
        /// the method's own exception (not a <see cref="TargetInvocationException"/>), with its original stack trace.
        /// </summary>
        public static object Invoke(MethodInfo method, object instance, object[] args)
        {
            try
            {
                return method.Invoke(instance, args);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw; // unreachable: Throw() never returns
            }
        }

        /// <summary>Strips reflection's <see cref="TargetInvocationException"/> wrapper(s) off a failure.</summary>
        public static Exception Unwrap(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null)
                e = e.InnerException;
            return e;
        }
    }
}
