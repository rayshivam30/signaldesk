namespace SignalDesk.Application.Common.Models;

public class ApiResponse<T>
{
    public T Data { get; set; } = default!;

    public static ApiResponse<T> Success(T data) => new() { Data = data };
}
