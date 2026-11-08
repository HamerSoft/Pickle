using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace HamerSoft.Pickle.Editor.Execution
{
    /// <summary>
    /// The one place Pickle drives a step's or hook's coroutine and invokes its method. Everything that runs user
    /// code (<see cref="ScenarioRunner"/>, <see cref="HookRegistry"/>, the built-in Eventually step) goes through
    /// here, so failures are caught, unwrapped and reported the same way everywhere, and an enumerator that is
    /// abandoned part-way is always disposed.
    /// </summary>
    internal static class CoroutineRunner
    {
        /// <summary>Upper bound on <see cref="RunSynchronously"/> iterations before a routine is given up on.</summary>
        public const int MAX_SYNCHRONOUS_ITERATIONS = 10000;

        /// <summary>
        /// Yields every value <paramref name="inner"/> produces until it finishes. A yielded value that is itself an
        /// <see cref="IEnumerator"/> (a nested coroutine, e.g. <c>yield return Helper();</c>) is not handed on: it
        /// is pumped here, recursively, so a failure inside it is caught exactly like a failure in
        /// <paramref name="inner"/> itself. If advancing any of them throws, the (unwrapped) exception is handed to
        /// <paramref name="onFailure"/> and pumping stops; nothing propagates. Every enumerator started here is
        /// disposed when pumping ends for any reason, including the returned enumerator itself being disposed early.
        /// </summary>
        public static IEnumerator Run(IEnumerator inner, Action<Exception> onFailure)
        {
            // Innermost enumerator on top. Flattened with an explicit stack rather than nested Pump calls so the
            // dispose order (innermost first) and the single failure path stay obvious.
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            try
            {
                while (stack.Count > 0)
                {
                    var top = stack.Peek();
                    bool moved;
                    object current = null;
                    Exception failure = null;
                    try
                    {
                        moved = top.MoveNext();
                        if (moved)
                            current = top.Current;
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
                    {
                        (stack.Pop() as IDisposable)?.Dispose();
                        continue;
                    }

                    if (current is IEnumerator nested)
                    {
                        stack.Push(nested);
                        continue;
                    }

                    yield return current;
                }
            }
            finally
            {
                while (stack.Count > 0)
                    (stack.Pop() as IDisposable)?.Dispose();
            }
        }

        /// <summary>
        /// Advances <paramref name="routine"/> without waiting for frames, for cleanup paths that cannot yield back
        /// to Unity's frame loop. Gives up after <paramref name="maxIterations"/> steps so a routine that waits on
        /// something only a later frame can bring (e.g. <c>while (!done) yield return null;</c>) cannot hang the
        /// Editor. Returns whether the routine finished. Exceptions propagate. The routine is always
        /// disposed.
        /// </summary>
        public static bool RunSynchronously(IEnumerator routine, int maxIterations = MAX_SYNCHRONOUS_ITERATIONS)
        {
            try
            {
                for (var i = 0; i < maxIterations; i++)
                {
                    if (!routine.MoveNext())
                        return true;
                }

                return false;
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
