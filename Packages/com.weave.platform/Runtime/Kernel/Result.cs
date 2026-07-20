#nullable enable

using System;

namespace Weave.Kernel
{
    public readonly struct Result
    {
        private Result(bool isSuccess, Error error)
        {
            IsSuccess = isSuccess;
            Error = error;
        }

        public bool IsSuccess { get; }

        public Error Error { get; }

        public static Result Success()
        {
            return new Result(true, default);
        }

        public static Result Failure(Error error)
        {
            return new Result(false, error);
        }
    }

    public readonly struct Result<T>
    {
        private readonly T _value;

        private Result(bool isSuccess, T value, Error error)
        {
            IsSuccess = isSuccess;
            _value = value;
            Error = error;
        }

        public bool IsSuccess { get; }

        public Error Error { get; }

        public T Value => IsSuccess
            ? _value
            : throw new InvalidOperationException("A failed result has no value.");

        public static Result<T> Success(T value)
        {
            return new Result<T>(true, value, default);
        }

        public static Result<T> Failure(Error error)
        {
            return new Result<T>(false, default!, error);
        }
    }
}
