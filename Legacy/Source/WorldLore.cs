using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Legacy
{
    // --- IA local (Ollama) - ver 3_sistema_contexto_lore.md ---
    //
    // RAG local y estatico: al iniciar el server se lee "world_lore.json" (carpeta del
    // servidor, junto al ejecutable) una unica vez y se guarda en memoria. Cuando un jugador
    // interactua con un NPC con IA habilitada, BuildSystemBlock arma el bloque de sistema
    // (rol del NPC + historia/geografia relevante) que se antepone al PersonalityPrompt del
    // NPC (ver npc.PersonalityPrompt, 1_arquitectura_e_intercepcion.md) antes de mandarlo a
    // AIService.SendToNPCAsync como "npcPrompt" (2_cliente_ollama_servicio.md).
    static class WorldLore
    {
        private const string LoreFileName = "world_lore.json";

        // Si world_lore.json no existe o es invalido, el sistema sigue funcionando: el bloque
        // de sistema simplemente no incluye contexto de mundo (solo el rol del NPC).
        public static bool Loaded { get; private set; }

        private static WorldLoreData? _data;

        private sealed class WorldLoreData
        {
            [JsonPropertyName("worldName")]
            public string WorldName { get; set; } = string.Empty;

            [JsonPropertyName("history")]
            public string History { get; set; } = string.Empty;

            [JsonPropertyName("cities")]
            public Dictionary<string, CityLore> Cities { get; set; } = new();

            [JsonPropertyName("roles")]
            public Dictionary<string, string> Roles { get; set; } = new();
        }

        private sealed class CityLore
        {
            [JsonPropertyName("description")]
            public string Description { get; set; } = string.Empty;

            [JsonPropertyName("facts")]
            public List<string> Facts { get; set; } = new();
        }

        // '
        // Lee world_lore.json de la carpeta del servidor (Declaraciones.IniPath) al iniciar.
        // Se llama una sola vez desde General.Main(). No lanza: si falta el archivo o esta mal
        // formado, loguea y sigue sin contexto de mundo.

        public static void Load()
        {
            string path = Path.Combine(Declaraciones.IniPath, LoreFileName);

            try
            {
                if (!File.Exists(path))
                {
                    Console.WriteLine($"WorldLore: no se encontro {LoreFileName} en \"{Declaraciones.IniPath}\". Los NPCs con IA no tendran contexto de mundo.");
                    _data = null;
                    Loaded = false;
                    return;
                }

                string json = File.ReadAllText(path);
                _data = JsonSerializer.Deserialize<WorldLoreData>(json);
                Loaded = _data != null;

                Console.WriteLine(Loaded
                    ? $"WorldLore: {LoreFileName} cargado ({_data!.Cities.Count} ciudades, {_data.Roles.Count} roles)."
                    : $"WorldLore: {LoreFileName} esta vacio o mal formado.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"WorldLore: error leyendo {LoreFileName}: " + ex.Message);
                _data = null;
                Loaded = false;
            }
        }

        // '
        // Arma el bloque de sistema para un NPC puntual: su rol dentro del mundo + la
        // historia general + los datos de la ciudad donde vive (npc.Ciudad), extraidos de
        // world_lore.json. Este bloque se antepone al PersonalityPrompt propio del NPC.
        //
        // @param npcIndex Indice del NPC en Declaraciones.Npclist.

        public static string BuildSystemBlock(short npcIndex)
        {
            if (npcIndex <= 0 || npcIndex > Declaraciones.MAXNPCS)
                return string.Empty;

            return BuildSystemBlock(ref Declaraciones.Npclist[npcIndex]);
        }

        internal static string BuildSystemBlock(ref Declaraciones.npc npc)
        {
            string role = ResolveRole(npc.NPCtype);

            var sb = new StringBuilder();
            sb.AppendLine($"Sos {npc.name}, {role} del mundo de Argentum. Mantenete siempre en personaje.");

            if (_data != null)
            {
                if (!string.IsNullOrWhiteSpace(_data.History))
                    sb.AppendLine(_data.History.Trim());

                string cityKey = Enum.IsDefined(typeof(Declaraciones.eCiudad), (int)npc.Ciudad) ? ((Declaraciones.eCiudad)npc.Ciudad).ToString() : string.Empty;

                if (!string.IsNullOrEmpty(cityKey) && _data.Cities.TryGetValue(cityKey, out CityLore? city) && city != null)
                {
                    if (!string.IsNullOrWhiteSpace(city.Description))
                        sb.AppendLine(city.Description.Trim());

                    foreach (string fact in city.Facts)
                        sb.AppendLine("- " + fact);
                }

                if (_data.Roles.TryGetValue(role, out string? roleFlavor) && !string.IsNullOrWhiteSpace(roleFlavor))
                    sb.AppendLine(roleFlavor.Trim());
            }

            return sb.ToString().TrimEnd();
        }

        // Deriva un rol generico a partir del tipo funcional del NPC. La personalidad
        // especifica (ej. "tabernero gruñón que solo vende cerveza cara") sigue viviendo en
        // npc.PersonalityPrompt, cargado por NPC desde su propio archivo de definicion.
        private static string ResolveRole(Declaraciones.eNPCType type)
        {
            switch (type)
            {
                case Declaraciones.eNPCType.GuardiaReal:
                    return "guardia real";
                case Declaraciones.eNPCType.Guardiascaos:
                    return "guardia de la Legion Oscura";
                case Declaraciones.eNPCType.Entrenador:
                    return "entrenador de criaturas";
                case Declaraciones.eNPCType.Banquero:
                    return "banquero";
                case Declaraciones.eNPCType.Revividor:
                    return "sacerdote";
                case Declaraciones.eNPCType.ResucitadorNewbie:
                    return "sacerdote de novatos";
                case Declaraciones.eNPCType.Noble:
                    return "noble";
                case Declaraciones.eNPCType.Timbero:
                    return "timbero";
                case Declaraciones.eNPCType.Gobernador:
                    return "gobernador de la ciudad";
                case Declaraciones.eNPCType.Pretoriano:
                    return "pretoriano";
                case Declaraciones.eNPCType.DRAGON:
                    return "dragon";
                default:
                    return "habitante";
            }
        }
    }
}
