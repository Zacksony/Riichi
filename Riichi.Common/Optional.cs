using System;
using System.Runtime.ExceptionServices;

namespace Riichi.Common;

/// <summary>Stores the value, success flag, and optional exception for an operation.</summary>
/// <typeparam name="T">The type of the result value.</typeparam>
/// <param name="Result">The value returned by the operation.</param>
/// <param name="Succeed"><see langword="true"/> if the operation succeeded.</param>
/// <param name="Exception">The exception associated with a failure, if any.</param>
public readonly record struct Optional<T>(T? Result, bool Succeed, Exception? Exception = null)
{
    /// <summary>Creates a successful result with the supplied value.</summary>
    public static Optional<T> Successful(T result) => new(result, Succeed: true, Exception: null);

    /// <summary>Creates a failed result with the default value of <typeparamref name="T"/> and an optional exception.</summary>
    public static Optional<T> Failed(Exception? exception = null) => new(default, Succeed: false, Exception: exception);

    /// <summary>Gets the non-null result value.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Result"/> is <see langword="null"/>.</exception>
    public T NonNullResult
    {
        get
        {
            if (Result is null)
            {
                throw new InvalidOperationException("Result is null.");
            }

            return Result!;
        }
    }

    /// <summary>Returns this result on success or throws the recorded exception with its original stack trace on failure.</summary>
    /// <exception cref="InvalidOperationException">The operation failed without a recorded exception.</exception>
    public Optional<T> ThrowIfFailed()
    {
        if (!Succeed)
        {
            ExceptionDispatchInfo.Throw(Exception ?? new InvalidOperationException("The operation failed without a recorded exception."));
        }

        return this;
    }
}
