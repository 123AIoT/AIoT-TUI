namespace AIoT.ByoeCliShell.Runtime;

internal interface IDisposableClient : IDisposable
{
    string Protocol { get; }
    string Read(string address, string type);
    void Write(string address, string value, string type);
}

internal sealed class ReflectionClient(string protocol, object instance, Action<object> disposeAction) : IDisposableClient
{
    public string Protocol { get; } = protocol;

    public string Read(string address, string type)
    {
        var normalized = type.Trim().ToLowerInvariant();

        return normalized switch
        {
            "bool" => ReadScalar("ReadBool", address),
            "float" => ReadScalar("ReadFloat", address),
            "string" => ReadString(address),
            "int" or "short" or "int16" => ReadScalar("ReadInt16", address),
            "ushort" or "uint16" or "word" => ReadScalar("ReadUInt16", address),
            "uint" or "uint32" or "dword" => ReadScalar("ReadUInt32", address),
            "long" or "int64" => ReadScalar("ReadInt64", address),
            "ulong" or "uint64" => ReadScalar("ReadUInt64", address),
            _ => ReadScalar("ReadInt32", address)
        };
    }

    public void Write(string address, string value, string type)
    {
        var normalized = type.Trim().ToLowerInvariant();
        object? result;

        result = normalized switch
        {
            "bool" => InvokeWrite(address, bool.Parse(value)),
            "float" => InvokeWrite(address, float.Parse(value)),
            "string" => InvokeWrite(address, value),
            // Byoe 的 D/MW/DM 等地址是 16 位寄存器；旧的通用 "int" 按 Int32
            // 写入会一次写两个字，部分 PLC 对 MW 写直接回异常。int 按 Int16，
            // 需要 32 位的调用方显式用 int32。
            "int" or "short" or "int16" => InvokeWrite(address, short.Parse(value)),
            "ushort" or "uint16" or "word" => InvokeWrite(address, ushort.Parse(value)),
            "uint" or "uint32" or "dword" => InvokeWrite(address, uint.Parse(value)),
            "long" or "int64" => InvokeWrite(address, long.Parse(value)),
            "ulong" or "uint64" => InvokeWrite(address, ulong.Parse(value)),
            _ => InvokeWrite(address, int.Parse(value))
        };

        ReflectionHelper.EnsureOperationSuccess(result, "Write");
    }

    public void Dispose() => disposeAction(instance);

    private string ReadScalar(string methodName, string address)
    {
        var method = instance.GetType().GetMethod(methodName, [typeof(string)])
                     ?? throw new InvalidOperationException($"Read method {methodName}(string) not found.");

        var result = method.Invoke(instance, [address]);
        return ReadOperateResultContent(result);
    }

    private string ReadString(string address)
    {
        var method = instance.GetType().GetMethod("ReadString", [typeof(string)])
                     ?? instance.GetType().GetMethod("ReadString", [typeof(string), typeof(ushort), typeof(System.Text.Encoding)]);

        if (method is null)
            throw new InvalidOperationException("ReadString method not found.");

        object? result;
        if (method.GetParameters().Length == 1)
        {
            result = method.Invoke(instance, [address]);
        }
        else
        {
            result = method.Invoke(instance, [address, (ushort)64, System.Text.Encoding.ASCII]);
        }

        return ReadOperateResultContent(result);
    }

    private object? InvokeWrite(string address, object typedValue)
    {
        var method = instance.GetType().GetMethod("Write", [typeof(string), typedValue.GetType()])
                     ?? throw new InvalidOperationException($"Write(string,{typedValue.GetType().Name}) not found.");

        return method.Invoke(instance, [address, typedValue]);
    }

    private static string ReadOperateResultContent(object? result)
    {
        if (result is null)
            throw new InvalidOperationException("Read returned null.");

        var type = result.GetType();
        var isSuccess = (bool)(type.GetProperty("IsSuccess")?.GetValue(result)
                               ?? throw new InvalidOperationException("OperateResult has no IsSuccess."));

        if (!isSuccess)
        {
            var message = (string?)type.GetProperty("Message")?.GetValue(result) ?? "Read failed.";
            throw new InvalidOperationException(message);
        }

        var content = type.GetProperty("Content")?.GetValue(result);
        return content?.ToString() ?? string.Empty;
    }
}
