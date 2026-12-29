namespace Vispl.HRManagement.BM.ITF.Admin;

/// <summary>A master value cannot be erased because other records still store its code.</summary>
public sealed class MasterInUseException(string usage) : InvalidOperationException($"In use by {usage}.");
