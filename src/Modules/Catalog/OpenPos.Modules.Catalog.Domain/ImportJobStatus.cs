// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Lifecycle of an import job.</summary>
public enum ImportJobStatus
{
    /// <summary>The file was uploaded and is waiting for validation.</summary>
    Uploaded,

    /// <summary>The worker is validating the file.</summary>
    Validating,

    /// <summary>The file was validated and can be applied.</summary>
    Validated,

    /// <summary>The worker is applying the file.</summary>
    Applying,

    /// <summary>The file was applied.</summary>
    Completed,

    /// <summary>The job failed.</summary>
    Failed,
}
