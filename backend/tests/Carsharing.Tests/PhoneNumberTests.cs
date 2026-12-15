using Carsharing.Application.Common;

namespace Carsharing.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("+996555123456", "+996555123456")]
    [InlineData("+996 555 123 456", "+996555123456")]
    [InlineData("996555123456", "+996555123456")]
    [InlineData("0555 12-34-56", "+996555123456")]
    [InlineData("(0700) 123 456", "+996700123456")]
    [InlineData("555123456", "+996555123456")]
    public void Normalizes_common_formats(string input, string expected)
    {
        Assert.True(PhoneNumber.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("+7 701 123 45 67")]   // Kazakhstan, not supported
    [InlineData("+555123456")]          // "+" without country code
    [InlineData("055512345a")]
    [InlineData("000123456")]           // local part can't start with 0
    [InlineData("99655512345")]         // one digit short
    public void Rejects_invalid_numbers(string? input)
    {
        Assert.False(PhoneNumber.TryNormalize(input, out _));
    }
}
