namespace Fantasia;
internal static class Service
{
    public static FakeLogger Logger = new();
    internal sealed class FakeLogger { public void Error(Exception e,string message)=>throw new Exception(message,e); }
}

