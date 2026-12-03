using System;
using System.Composition;
using ICSharpCode.ILSpy.TreeNodes;
using ICSharpCode.ILSpyX.Abstractions;

namespace Longhorn.ResourceReader.ILSpy
{
    [Export(typeof(IResourceNodeFactory))]
    [Shared]
    public sealed class LonghornResourceNodeFactory : IResourceNodeFactory
    {
        public ITreeNode CreateNode(ICSharpCode.Decompiler.Metadata.Resource resource)
        {
            if (resource == null || !resource.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                return null;
            return new LonghornResourceSetNode(resource.Name, resource.TryOpenStream);
        }
    }
}
