extern alias GameJson;

using System;
using System.Reflection;
using EFT;
using GameJson::Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using QuestingBots.Helpers;
using SPTushonka.Reflection.Patching;

namespace QuestingBots.Patches
{
    internal class ServerRequestPatch : ModulePatch
    {
        private const string BotGenerationEndpoint = "/client/game/bot/generate";

        protected override MethodBase GetTargetMethod()
        {
            return typeof(BackendRequestParams).GetMethod(nameof(BackendRequestParams.CreateFromLegacyParams), new[] { typeof(SendRequest) })!;
        }

        [PatchPrefix]
        protected static void PatchPrefix(ref SendRequest legacyParams)
        {
            if (!legacyParams.Url.EndsWith(BotGenerationEndpoint, StringComparison.Ordinal))
            {
                return;
            }

            string original = GameJson::Newtonsoft.Json.JsonConvert.SerializeObject(legacyParams.Params, EftJsonConverters.SerializerSettings);
            var request = Newtonsoft.Json.Linq.JObject.Parse(original);
            if (request["conditions"] is not Newtonsoft.Json.Linq.JArray conditions)
            {
                return;
            }

            bool generate = RaidHelpers.ShouldSpawnPScavByChance();
            foreach (Newtonsoft.Json.Linq.JObject condition in conditions)
            {
                string? role = (condition["Role"] ?? condition["role"])?.ToString();
                condition["GeneratePScav"] = generate && Enum.TryParse(role, true, out WildSpawnType type)
                    && type is WildSpawnType.assault or WildSpawnType.assaultGroup;
            }

            legacyParams.Params = GameJson::Newtonsoft.Json.Linq.JObject.Parse(request.ToString(Formatting.None));
        }
    }
}
