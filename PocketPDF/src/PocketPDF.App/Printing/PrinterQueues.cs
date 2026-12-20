using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>Finds an installed print queue by its full name. Shared by the printer list, the capability query and the job service.</summary>
internal static class PrinterQueues
{
    public static readonly EnumeratedPrintQueueTypes[] Kinds = [EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections];

    /// <summary>The caller owns (and disposes) the returned queue and its server. Returns null when no queue has that name.</summary>
    public static (LocalPrintServer Server, PrintQueue Queue)? Find(string fullName)
    {
        var server = new LocalPrintServer();
        try
        {
            PrintQueue? found = null;
            foreach (var queue in server.GetPrintQueues(Kinds))
            {
                if (found is null && string.Equals(queue.FullName, fullName, StringComparison.OrdinalIgnoreCase)) found = queue;
                else queue.Dispose();
            }
            if (found is null) { server.Dispose(); return null; }
            return (server, found);
        }
        catch { server.Dispose(); throw; }
    }
}
