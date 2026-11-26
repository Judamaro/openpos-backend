// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Time;

namespace OpenPos.Infrastructure.Security;

internal sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
