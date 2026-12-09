using System;
using System.Collections.Generic;
using System.Text;

namespace Riichi.Common;

public readonly record struct Optional<T>(T? Result, bool Succeed, Exception? Exception = null)
{
    public static Optional<T> Successful(T result) => new(result, Succeed: true, Exception: null);

    public static Optional<T> Failed(Exception? exception = null) => new(default, Succeed: false, Exception: exception);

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

    public Optional<T> ThrowIfFailed()
    {
        if (!Succeed && Exception is not null)
        {
            throw Exception;
        }

        return this;
    }
}
