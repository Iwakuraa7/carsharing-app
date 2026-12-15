using System.Globalization;

namespace Carsharing.Application.Common;

/// <summary>Money is stored in tyiyn (1 som = 100 tyiyn).</summary>
public static class Money
{
    public static string Format(long tyiyn) =>
        (tyiyn % 100 == 0
            ? (tyiyn / 100).ToString("N0", CultureInfo.InvariantCulture)
            : (tyiyn / 100m).ToString("N2", CultureInfo.InvariantCulture)).Replace(",", " ") + " som";
}
