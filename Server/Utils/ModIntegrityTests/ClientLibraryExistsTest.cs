using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace QuestingBots.Utils.ModIntegrityTests;

internal class ClientLibraryExistsTest(ConfigUtil configUtil) : Internal.IModIntegrityTest
{
    private const string ClientAssemblyName = ModInfo.MODNAME + "-Client";
    private const string ClientPath = $"{ModInfo.RELATIVE_PATH_TO_SPT_INSTALL}../../BepInEx/plugins/{ModInfo.MODNAME}/{ClientAssemblyName}.dll";

    public bool? Result { get; private set; }
    public string? FailureMessage { get; private set; }

    public void Run()
    {
        string path = Path.GetFullPath(Path.Combine(configUtil.ServerModDirectory, ClientPath));
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            Result = pe.HasMetadata && IsCompatible(pe.GetMetadataReader());
            if (Result == false)
            {
                FailureMessage = $"Incompatible client library at {path}. Install the matching Questing Bots {ModInfo.MOD_VERSION} client for SPT {ModInfo.SPT_VERSION_COMPATIBILITY}.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            Result = false;
            FailureMessage = $"Could not read the Questing Bots client library at {path}: {ex.Message}";
        }
    }

    private static bool IsCompatible(MetadataReader reader)
    {
        if (!reader.IsAssembly)
        {
            return false;
        }

        AssemblyDefinition assembly = reader.GetAssemblyDefinition();
        if (!reader.StringComparer.Equals(assembly.Name, ClientAssemblyName) || assembly.Version != new Version(ModInfo.MOD_VERSION + ".0"))
        {
            return false;
        }

        foreach (CustomAttributeHandle handle in assembly.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference ||
                reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is not { Kind: HandleKind.TypeReference } parent)
            {
                continue;
            }

            TypeReference type = reader.GetTypeReference((TypeReferenceHandle)parent);
            if (!reader.StringComparer.Equals(type.Namespace, "System.Reflection") ||
                !reader.StringComparer.Equals(type.Name, "AssemblyMetadataAttribute"))
            {
                continue;
            }

            BlobReader data = reader.GetBlobReader(attribute.Value);
            if (data.ReadUInt16() == 1 && data.ReadSerializedString() == "SPTVersion")
            {
                return data.ReadSerializedString() == ModInfo.SPT_VERSION_COMPATIBILITY;
            }
        }

        return false;
    }
}
