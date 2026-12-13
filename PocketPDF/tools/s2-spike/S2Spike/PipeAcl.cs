using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
namespace S2Spike;

[SupportedOSPlatform("windows")]
internal static class PipeAcl
{
    /// <summary>Reads the pipe's access list. It does not try to connect as a second user.</summary>
    public static (bool OnlyCurrentUser, string Detail) Inspect(PipeStream pipe)
    {
        var me = WindowsIdentity.GetCurrent().User!;
        var rules = pipe.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        var allowed = rules.Where(r => r.AccessControlType == AccessControlType.Allow).ToList();
        return (allowed.Count > 0 && allowed.All(r => r.IdentityReference.Equals(me)),
            $"allow rules: {allowed.Count}, all for the current user: {allowed.All(r => r.IdentityReference.Equals(me))}");
    }
}
