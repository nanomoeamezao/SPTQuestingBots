using Newtonsoft.Json.Linq;
using QuestingBots.Models.Questing;
using System;
using System.Linq;

namespace QuestingBots.Helpers
{
    internal static class QuestDefinitionValidator
    {
        internal static void NormalizeEftZones(JObject quest)
        {
            if (quest["conditions"] is not JObject conditions)
            {
                return;
            }

            foreach (var condition in conditions.Descendants().OfType<JObject>().ToArray())
            {
                if (condition["conditionType"]?.Value<string>() is not ("LeaveItemAtLocation" or "PlaceBeacon") ||
                    condition["zoneId"] is not JValue { Type: JTokenType.String, Value: string id } ||
                    condition["zoneIds"] is JArray { Count: > 0 })
                {
                    continue;
                }

                condition["zoneIds"] = new JArray(id);
            }
        }

        internal static JArray Filter(string map, string json, Func<string, bool>? switchExists, Func<string, bool>? doorExists, Action<string> report)
        {
            var accepted = new JArray();
            foreach (var entry in JArray.Parse(json))
            {
                if (entry is not JObject quest || quest["objectives"] is not JArray objectives)
                {
                    report($"{map}: excluded quest without an objectives array");
                    continue;
                }

                var validObjectives = new JArray();
                for (int index = 0; index < objectives.Count; index++)
                {
                    if (objectives[index] is JObject objective)
                    {
                        string? error = CheckObjective(objective, switchExists, doorExists);
                        if (error == null)
                        {
                            validObjectives.Add(objective);
                            continue;
                        }
                        report($"{map}: excluded {quest["name"]} objective {index + 1}: {error}");
                    }
                    else
                    {
                        report($"{map}: excluded {quest["name"]} objective {index + 1}: expected an object");
                    }
                }

                if (validObjectives.Count > 0)
                {
                    quest["objectives"] = validObjectives;
                    accepted.Add(quest);
                }
            }

            return accepted;
        }

        private static string? CheckObjective(JObject objective, Func<string, bool>? switchExists, Func<string, bool>? doorExists)
        {
            var doorToken = objective["doorIDToUnlock"];
            if (doorToken?.Type is not (null or JTokenType.Null or JTokenType.String))
            {
                return $"invalid door ID {doorToken}";
            }

            string? door = doorToken?.Value<string>();
            if (!string.IsNullOrEmpty(door) && doorExists?.Invoke(door) == false)
            {
                return $"door '{door}' was not found";
            }

            if (objective["steps"] is not JArray { Count: > 0 } steps)
            {
                return "missing steps";
            }

            for (int index = 0; index < steps.Count; index++)
            {
                if (steps[index] is not JObject step || !HasFinitePosition(step["position"]))
                {
                    return $"step {index + 1} has invalid position {(steps[index] as JObject)?["position"]}";
                }

                var actionToken = step["stepType"];
                if (actionToken?.Type is not (null or JTokenType.Null or JTokenType.String or JTokenType.Integer))
                {
                    return $"step {index + 1} has invalid action {actionToken}";
                }

                string action = actionToken?.Value<string>() ?? nameof(QuestAction.MoveToPosition);
                if (!Enum.TryParse(action, true, out QuestAction parsedAction) || !Enum.IsDefined(parsedAction) || parsedAction == QuestAction.Undefined)
                {
                    return $"step {index + 1} has unknown action '{action}'";
                }

                if (parsedAction == QuestAction.ToggleSwitch)
                {
                    var switchToken = step["switchID"];
                    if (switchToken?.Type is not (null or JTokenType.Null or JTokenType.String))
                    {
                        return $"step {index + 1} has invalid switch ID {switchToken}";
                    }

                    string? id = switchToken?.Value<string>();
                    if (string.IsNullOrWhiteSpace(id) || switchExists?.Invoke(id) == false)
                    {
                        return $"switch '{id}' was not found";
                    }
                }
            }

            return null;
        }

        private static bool HasFinitePosition(JToken? value)
        {
            if (value is not JObject position)
            {
                return false;
            }

            return IsFinite(position["x"]) && IsFinite(position["y"]) && IsFinite(position["z"]);
        }

        private static bool IsFinite(JToken? value)
        {
            return value?.Type is JTokenType.Float or JTokenType.Integer && float.IsFinite(value.Value<float>());
        }
    }
}
