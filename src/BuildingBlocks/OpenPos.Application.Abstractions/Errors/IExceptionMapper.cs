// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Application.Abstractions.Errors;

/// <summary>Maps infrastructure exceptions (e.g. EF concurrency conflicts) to domain errors without the web layer knowing the library.</summary>
public interface IExceptionMapper
{
    /// <summary>Returns the error for <paramref name="exception"/>, or null when this mapper does not handle it.</summary>
    Error? Map(Exception exception);
}
