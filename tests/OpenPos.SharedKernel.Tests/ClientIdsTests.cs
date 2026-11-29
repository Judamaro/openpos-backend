// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class ClientIdsTests
{
    [Fact]
    public void IsUuidV7_WithAVersion7Guid_ReturnsTrue() =>
        Assert.True(ClientIds.IsUuidV7(Guid.CreateVersion7()));

    [Fact]
    public void IsUuidV7_WithAVersion4Guid_ReturnsFalse() =>
        Assert.False(ClientIds.IsUuidV7(Guid.NewGuid()));

    [Fact]
    public void IsUuidV7_WithTheEmptyGuid_ReturnsFalse() =>
        Assert.False(ClientIds.IsUuidV7(Guid.Empty));

    [Fact]
    public void IsUuidV7_WithAVersion7GuidOfAnotherVariant_ReturnsFalse() =>
        Assert.False(ClientIds.IsUuidV7(Guid.Parse("01890a5d-ac96-774b-ccff-de5a3ad3cd6e")));
}
