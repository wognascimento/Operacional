namespace Operacional.DataBase;

internal static class DataRomaneioDesmontagem
{
    internal static DateTime Resolver(DateTime? inicioDesmontagem, DateTime hoje) =>
        inicioDesmontagem?.Date ?? new DateTime(hoje.Year, 12, 31);
}
