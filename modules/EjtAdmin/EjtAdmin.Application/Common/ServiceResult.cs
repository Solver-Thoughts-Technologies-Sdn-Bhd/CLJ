namespace EjtAdmin.Application.Common;

public class ServiceResult
{
    public bool Succeeded { get; init; }
    public string[] Errors { get; init; } = [];
    public static ServiceResult Ok() => new() { Succeeded = true };
    public static ServiceResult Fail(params string[] errors) => new() { Succeeded = false, Errors = errors };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Value { get; init; }
    public static ServiceResult<T> Ok(T value) => new() { Succeeded = true, Value = value };
    public new static ServiceResult<T> Fail(params string[] errors) => new() { Succeeded = false, Errors = errors };
}
