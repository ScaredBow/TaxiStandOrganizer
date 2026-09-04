#if NETFRAMEWORK
namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Compiler marker required for init-only members and records when the
    /// official mod project targets .NET Framework 4.8.
    /// </summary>
    internal static class IsExternalInit
    {
    }
}
#endif
