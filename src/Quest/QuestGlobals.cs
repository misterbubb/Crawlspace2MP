#if QUEST
// The interop assemblies prefix the game's own namespaces with "Il2Cpp". Importing them here lets the
// shared source keep its PC using directives.
global using Il2Cpp;
global using Il2CppTMPro;
global using Il2CppGorillaLocomotion;

namespace TMPro { internal static class QuestNamespace { } }
namespace GorillaLocomotion { internal static class QuestNamespace { } }
#endif
