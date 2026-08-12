using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Legacy
{
    // Servicio de acceso a modelos de lenguaje: Kimi AI o Ollama local.
    // El resto del codigo base (modulos NPCs, Protocol, etc.) es 100% estatico y no usa
    // un contenedor de DI en ningun lado (ver Server/Program.cs: solo llama a General.Main()),
    // asi que esta clase es un singleton estatico: un unico HttpClient compartido para todo
    // el proceso, igual que NPCs, Protocol o Matematicas.
    static class AIService
    {
        private const string DefaultFallbackMessage = "*El NPC te mira en silencio, como si no pudiera encontrar las palabras...*";

        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(60)
        };

        private static string _provider = "kimi";
        private static string _kimiApiKey = "";
        private static string _kimiModel = "moonshot-v1";
        private static string _kimiEndpoint = "https://api.moonshot.cn/v1/chat/completions";
        private static string _ollamaUrl = "http://localhost:11434/api/generate";
        private static bool _initialized = false;

        private static void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            var emptySpaces = 0;

            try
            {
                string provider = ES.GetVar(Declaraciones.IniPath + "Server.ini", "IA", "Provider", EmptySpaces: ref emptySpaces);
                if (!string.IsNullOrWhiteSpace(provider))
                    _provider = provider.ToLower();

                string kimiKey = ES.GetVar(Declaraciones.IniPath + "Server.ini", "IA", "KimiApiKey", EmptySpaces: ref emptySpaces);
                if (!string.IsNullOrWhiteSpace(kimiKey))
                    _kimiApiKey = kimiKey;

                string kimiModel = ES.GetVar(Declaraciones.IniPath + "Server.ini", "IA", "KimiModel", EmptySpaces: ref emptySpaces);
                if (!string.IsNullOrWhiteSpace(kimiModel))
                    _kimiModel = kimiModel;

                string kimiEndpoint = ES.GetVar(Declaraciones.IniPath + "Server.ini", "IA", "KimiEndpoint", EmptySpaces: ref emptySpaces);
                if (!string.IsNullOrWhiteSpace(kimiEndpoint))
                    _kimiEndpoint = kimiEndpoint;

                string ollamaUrl = ES.GetVar(Declaraciones.IniPath + "Server.ini", "IA", "OllamaUrl", EmptySpaces: ref emptySpaces);
                if (!string.IsNullOrWhiteSpace(ollamaUrl))
                    _ollamaUrl = ollamaUrl;

                Console.WriteLine($"AIService: Provider '{_provider}' configurado correctamente.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AIService: error cargando configuracion: {ex.Message}. Usando configuracion por defecto.");
            }
        }

        public static async Task<string> SendToNPCAsync(string npcPrompt, string userMessage, List<string> history)
        {
            EnsureInitialized();

            return _provider == "kimi"
                ? await SendToKimiAsync(npcPrompt, userMessage, history)
                : await SendToOllamaAsync(npcPrompt, userMessage, history);
        }

        private static async Task<string> SendToKimiAsync(string npcPrompt, string userMessage, List<string> history)
        {
            if (string.IsNullOrWhiteSpace(_kimiApiKey))
            {
                Console.WriteLine("AIService: KimiApiKey no configurada. Revisar Server.ini [IA] KimiApiKey=...");
                return DefaultFallbackMessage;
            }

            var messages = new List<object>();

            // System prompt mejorado
            string systemPrompt = BuildSystemPrompt(npcPrompt);
            messages.Add(new { role = "system", content = systemPrompt });

            // Historial reciente
            if (history != null && history.Count > 0)
            {
                foreach (string entry in history)
                {
                    if (entry.Contains(": "))
                    {
                        var parts = entry.Split(new[] { ": " }, 2, StringSplitOptions.None);
                        string role = parts[0].ToLower().Contains("jugador") ? "user" : "assistant";
                        messages.Add(new { role, content = parts[1] });
                    }
                }
            }

            // Mensaje actual del usuario
            messages.Add(new { role = "user", content = userMessage });

            var request = new { model = _kimiModel, messages };

            try
            {
                using var httpRequest = new HttpRequestMessage(HttpMethod.Post, _kimiEndpoint);
                httpRequest.Headers.Add("Authorization", $"Bearer {_kimiApiKey}");

                string jsonContent = JsonSerializer.Serialize(request);
                httpRequest.Content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                using var httpResponse = await Http.SendAsync(httpRequest).ConfigureAwait(false);

                if (!httpResponse.IsSuccessStatusCode)
                {
                    Console.WriteLine($"AIService: Kimi respondio {(int)httpResponse.StatusCode} ({httpResponse.ReasonPhrase}).");
                    return DefaultFallbackMessage;
                }

                string json = await httpResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
                var parsed = JsonSerializer.Deserialize<JsonElement>(json);

                if (parsed.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    if (choices[0].TryGetProperty("message", out var message) &&
                        message.TryGetProperty("content", out var content))
                    {
                        string response = content.GetString();
                        if (!string.IsNullOrWhiteSpace(response))
                            return SanitizeForClient(response.Trim());
                    }
                }

                return DefaultFallbackMessage;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"AIService: no se pudo conectar con Kimi: {ex.Message}");
                return DefaultFallbackMessage;
            }
            catch (TaskCanceledException ex)
            {
                Console.WriteLine($"AIService: tiempo de espera agotado consultando a Kimi: {ex.Message}");
                return DefaultFallbackMessage;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AIService: error inesperado consultando a Kimi: {ex.Message}");
                return DefaultFallbackMessage;
            }
        }

        private static async Task<string> SendToOllamaAsync(string npcPrompt, string userMessage, List<string> history)
        {
            var request = new OllamaRequest
            {
                Model = "llama3",
                Prompt = BuildPromptForOllama(npcPrompt, userMessage, history),
                Stream = false
            };

            try
            {
                using var content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");
                using var httpResponse = await Http.PostAsync(_ollamaUrl, content).ConfigureAwait(false);

                if (!httpResponse.IsSuccessStatusCode)
                {
                    Console.WriteLine($"AIService: Ollama respondio {(int)httpResponse.StatusCode} ({httpResponse.ReasonPhrase}).");
                    return DefaultFallbackMessage;
                }

                string json = await httpResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
                var parsed = JsonSerializer.Deserialize<OllamaResponse>(json);

                if (parsed == null || string.IsNullOrWhiteSpace(parsed.Response))
                    return DefaultFallbackMessage;

                return SanitizeForClient(parsed.Response.Trim());
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"AIService: no se pudo conectar con Ollama: {ex.Message}");
                return DefaultFallbackMessage;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AIService: error inesperado consultando a Ollama: {ex.Message}");
                return DefaultFallbackMessage;
            }
        }

        private static string BuildSystemPrompt(string npcPrompt)
        {
            var sb = new StringBuilder();

            sb.AppendLine("Eres un NPC en el mundo de Argentum Online.");
            sb.AppendLine();

            if (!string.IsNullOrWhiteSpace(npcPrompt))
            {
                sb.AppendLine("Tu rol y personalidad:");
                sb.AppendLine(npcPrompt.Trim());
                sb.AppendLine();
            }

            sb.AppendLine("Instrucciones importantes:");
            sb.AppendLine("- Responde de forma natural y conversacional, como una persona real.");
            sb.AppendLine("- Mantén tu identidad y personalidad, pero sé flexible en temas de conversación.");
            sb.AppendLine("- Puedes hablar sobre cualquier tema, no solo cosas de tu rol específico.");
            sb.AppendLine("- Si no sabes algo, admítelo o especula de forma coherente con tu personaje.");
            sb.AppendLine("- Responde en 1-3 frases cortas (máximo 30 palabras total).");
            sb.AppendLine("- Se conciso pero natural, sin sonar robótico.");

            return sb.ToString();
        }

        private static string SanitizeForClient(string text)
        {
            var enc = Encoding.GetEncoding("Windows-1252");
            string roundTripped = enc.GetString(enc.GetBytes(text));

            var sb = new StringBuilder(roundTripped.Length);
            foreach (char c in roundTripped)
            {
                if (c == '\r' || c == '\n' || c == '\t')
                    sb.Append(' ');
                else if (!char.IsControl(c))
                    sb.Append(c);
            }

            return sb.ToString().Trim();
        }

        private static string BuildPromptForOllama(string npcPrompt, string userMessage, List<string> history)
        {
            var sb = new StringBuilder();

            sb.Append(BuildSystemPrompt(npcPrompt));
            sb.AppendLine();
            sb.AppendLine();

            // Historial: conversaciones previas
            if (history != null && history.Count > 0)
            {
                sb.AppendLine("Conversacion previa:");
                foreach (string entry in history)
                    sb.AppendLine(entry);
                sb.AppendLine();
            }

            // Mensaje actual
            sb.Append("Jugador: " + userMessage + "\n");
            sb.Append("Tu respuesta:");

            return sb.ToString();
        }

        private sealed class OllamaRequest
        {
            [JsonPropertyName("model")]
            public string Model { get; set; }

            [JsonPropertyName("prompt")]
            public string Prompt { get; set; }

            [JsonPropertyName("stream")]
            public bool Stream { get; set; }
        }

        private sealed class OllamaResponse
        {
            [JsonPropertyName("response")]
            public string Response { get; set; }

            [JsonPropertyName("done")]
            public bool Done { get; set; }
        }
    }
}
