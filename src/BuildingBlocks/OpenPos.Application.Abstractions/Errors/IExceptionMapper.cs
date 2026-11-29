// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Errors;

/// <summary>Maps infrastructure exceptions (e.g. EF concurrency conflicts) to domain errors without the web layer knowing the library.</summary>
public interface IExceptionMapper
{
    /// <summary>Returns the error for <paramref name="exception"/>, or null when this mapper does not handle it.</summary>
    /// <param name="exception">Exception to translate.</param>
    /// <returns>The mapped error, or null.</returns>
    Error? Map(Exception exception);
}
