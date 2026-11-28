using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using GorillaNetworking;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Networking;

namespace KillaSelfTracker
{
    public sealed class TrackerController : MonoBehaviourPunCallbacks
    {
        private enum OverlayState
        {
            None,
            Creating,
            MissingWebhook,
            Verifying
        }

        private sealed class RoomSnapshot
        {
            public string RoomId = "unknown";
            public string Map = "unknown";
            public string Gamemode = "unknown";
            public string Region = "unknown";
            public string Players = "0";
        }

        private sealed class EventData
        {
            public string Name = "Unknown";
            public string ColorCode = "0, 0, 0";
            public string RoomId = "unknown";
            public string Map = "unknown";
            public string Gamemode = "unknown";
            public string Region = "unknown";
            public string Players = "0";
            public string Time = string.Empty;
        }

        private OverlayState _state = OverlayState.Creating;
        private string _message = "Creating Assets...";
        private string _gameRoot = string.Empty;
        private string _folderPath = string.Empty;
        private string _stylePath = string.Empty;
        private string _webhookPath = string.Empty;
        private string _webhook = string.Empty;
        private StyleSheet _style = new StyleSheet();
        private bool _ready;
        private bool _gameEnterSent;
        private RoomSnapshot? _lastRoom;
        private float _refreshTimer;
        private Texture2D? _black;
        private GUIStyle? _overlayText;

        private void Awake()
        {
            _gameRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
            _folderPath = Path.Combine(_gameRoot, "Killa's S-Tracker");
            _stylePath = Path.Combine(_folderPath, "Style.css");
            _webhookPath = Path.Combine(_folderPath, "webhook.txt");
            RebuildGui();
            StartCoroutine(Bootstrap());
        }

        private IEnumerator Bootstrap()
        {
            _state = OverlayState.Creating;
            _message = "Creating Assets...";
            yield return new WaitForSeconds(0.4f);

            EnsureAssets();
            yield return new WaitForSeconds(0.4f);

            while (true)
            {
                string webhook = ReadWebhook();
                if (webhook.Length > 0)
                {
                    _webhook = webhook;
                    break;
                }

                _state = OverlayState.MissingWebhook;
                _message = "Webhook Not Added\nPlease Add Your Webhook!\n" + _webhookPath;
                yield return null;
            }

            _style = StyleSheet.Load(_stylePath);
            _state = OverlayState.Verifying;
            _message = "Verifing Style.css";
            yield return new WaitForSeconds(1.2f);

            _state = OverlayState.None;
            _ready = true;
        }

        private void Update()
        {
            if (!_ready)
                return;

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                string webhook = ReadWebhook();
                if (webhook.Length > 0)
                    _webhook = webhook;
                _refreshTimer = 0.5f;
            }

            if (_gameEnterSent || GorillaTagger.Instance == null || GorillaTagger.Instance.offlineVRRig == null)
                return;

            _gameEnterSent = true;
            Send("game-enter", EmptySnapshot());
        }

        private void OnGUI()
        {
            if (_state == OverlayState.None)
                return;

            if (_black == null || _overlayText == null)
                RebuildGui();
            if (_black == null || _overlayText == null)
                return;

            int depth = GUI.depth;
            GUI.depth = 1000;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _black);
            float width = Mathf.Max(200f, Mathf.Min(Screen.width - 40f, 1000f));
            float height = Mathf.Max(160f, Mathf.Min(Screen.height - 40f, 420f));
            GUI.Label(new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height),
                _message, _overlayText);
            GUI.depth = depth;
        }

        public override void OnJoinedRoom()
        {
            RoomSnapshot snapshot = CaptureRoom() ?? EmptySnapshot();
            _lastRoom = snapshot;
            Send("room-join", snapshot);
        }

        public override void OnLeftRoom()
        {
            RoomSnapshot snapshot = CaptureRoom() ?? _lastRoom ?? EmptySnapshot();
            Send("room-leave", snapshot);
            _lastRoom = null;
        }

        private void EnsureAssets()
        {
            try
            {
                Directory.CreateDirectory(_folderPath);
                if (!File.Exists(_stylePath))
                    File.WriteAllText(_stylePath, StyleSheet.DefaultText, new UTF8Encoding(false));
                if (!File.Exists(_webhookPath))
                    File.WriteAllText(_webhookPath, string.Empty, new UTF8Encoding(false));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[KillaSelfTracker] Asset creation failed: " + exception.Message);
            }
        }

        private string ReadWebhook()
        {
            try
            {
                if (!File.Exists(_webhookPath))
                    return string.Empty;
                return File.ReadAllText(_webhookPath).Trim();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private void Send(string section, RoomSnapshot? snapshot)
        {
            if (!_ready || string.IsNullOrWhiteSpace(_webhook))
                return;
            StartCoroutine(SendWebhook(section, snapshot));
        }

        private IEnumerator SendWebhook(string section, RoomSnapshot? snapshot)
        {
            string webhook = ReadWebhook();
            if (webhook.Length == 0)
                webhook = _webhook;
            if (webhook.Length == 0)
                yield break;

            StyleEntry style = _style.Get(section);
            EventData data = CreateEventData(snapshot);
            string body = BuildPayload(style, data);
            byte[] bytes = Encoding.UTF8.GetBytes(body);

            UnityWebRequest request = new UnityWebRequest(webhook, "POST");
            request.uploadHandler = new UploadHandlerRaw(bytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
                Debug.LogWarning("[KillaSelfTracker] Webhook failed: " + request.error);
            request.Dispose();
        }

        private static EventData CreateEventData(RoomSnapshot? snapshot)
        {
            string name = "Unknown";
            string colorCode = "0, 0, 0";

            if (GorillaTagger.Instance != null && GorillaTagger.Instance.offlineVRRig != null)
            {
                VRRig rig = GorillaTagger.Instance.offlineVRRig;
                if (!string.IsNullOrWhiteSpace(rig.playerNameVisible))
                    name = rig.playerNameVisible.Trim();
                Color color = rig.playerColor;
                colorCode = Mathf.RoundToInt(color.r * 9f).ToString(CultureInfo.InvariantCulture) + ", " +
                            Mathf.RoundToInt(color.g * 9f).ToString(CultureInfo.InvariantCulture) + ", " +
                            Mathf.RoundToInt(color.b * 9f).ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                if (GorillaComputer.instance != null)
                {
                    string computerName = GorillaComputer.instance.currentName;
                    if (string.IsNullOrWhiteSpace(computerName))
                        computerName = GorillaComputer.instance.savedName;
                    if (!string.IsNullOrWhiteSpace(computerName))
                        name = computerName.Trim();
                }

                float red = PlayerPrefs.GetFloat("redValue", 0f);
                float green = PlayerPrefs.GetFloat("greenValue", 0f);
                float blue = PlayerPrefs.GetFloat("blueValue", 0f);
                colorCode = Mathf.RoundToInt(red * 9f).ToString(CultureInfo.InvariantCulture) + ", " +
                            Mathf.RoundToInt(green * 9f).ToString(CultureInfo.InvariantCulture) + ", " +
                            Mathf.RoundToInt(blue * 9f).ToString(CultureInfo.InvariantCulture);
            }

            RoomSnapshot room = snapshot ?? EmptySnapshot();
            return new EventData
            {
                Name = name,
                ColorCode = colorCode,
                RoomId = room.RoomId,
                Map = room.Map,
                Gamemode = room.Gamemode,
                Region = room.Region,
                Players = room.Players,
                Time = DateTime.UtcNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            };
        }

        private static RoomSnapshot? CaptureRoom()
        {
            Room? room = PhotonNetwork.CurrentRoom;
            if (room == null)
                return null;

            string roomId = string.IsNullOrWhiteSpace(room.Name) ? "unknown" : room.Name.Trim();
            string rawGamemode = "unknown";
            if (room.CustomProperties != null && room.CustomProperties.ContainsKey("gameMode"))
            {
                object value = room.CustomProperties["gameMode"];
                if (value != null && !string.IsNullOrWhiteSpace(value.ToString()))
                    rawGamemode = value.ToString()!.Trim();
            }
            if (rawGamemode == "unknown")
                rawGamemode = RawCurrentGameMode();
            SplitGameMode(rawGamemode, out string map, out string gamemode);

            string players = room.PlayerCount.ToString(CultureInfo.InvariantCulture);
            if (room.MaxPlayers > 0)
                players += " / " + room.MaxPlayers.ToString(CultureInfo.InvariantCulture);

            return new RoomSnapshot
            {
                RoomId = roomId,
                Map = map,
                Gamemode = gamemode,
                Region = CurrentRegion(),
                Players = players
            };
        }

        private static RoomSnapshot EmptySnapshot()
        {
            SplitGameMode(RawCurrentGameMode(), out string map, out string gamemode);
            return new RoomSnapshot
            {
                RoomId = "none",
                Map = map,
                Gamemode = gamemode,
                Region = CurrentRegion(),
                Players = "0"
            };
        }

        private static string RawCurrentGameMode()
        {
            try
            {
                if (GorillaComputer.instance != null && GorillaComputer.instance.currentGameModeText != null)
                {
                    string value = GorillaComputer.instance.currentGameModeText.Value;
                    if (!string.IsNullOrWhiteSpace(value))
                        return value.Trim();
                }
            }
            catch (Exception)
            {
            }

            return "unknown";
        }

        private static void SplitGameMode(string raw, out string map, out string gamemode)
        {
            map = "unknown";
            gamemode = "unknown";
            if (string.IsNullOrWhiteSpace(raw))
                return;

            string[] parts = raw.Split(';');
            if (parts.Length > 1)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    string candidate = parts[i].Trim();
                    if (!IsIgnoredSegment(candidate))
                    {
                        map = candidate;
                        break;
                    }
                }
            }

            int firstMode = parts.Length > 1 ? 1 : 0;
            for (int i = parts.Length - 1; i >= firstMode; i--)
            {
                string candidate = parts[i].Trim();
                if (!IsIgnoredSegment(candidate))
                {
                    gamemode = candidate;
                    break;
                }
            }
        }

        private static bool IsIgnoredSegment(string value)
        {
            return value.Length == 0 ||
                   value.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("NONE", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("NULL", StringComparison.OrdinalIgnoreCase);
        }

        private static string CurrentRegion()
        {
            try
            {
                string region = PhotonNetwork.CloudRegion;
                if (!string.IsNullOrWhiteSpace(region))
                    return region.Trim();
            }
            catch (Exception)
            {
            }

            return "unknown";
        }

        private static string BuildPayload(StyleEntry style, EventData data)
        {
            StringBuilder builder = new StringBuilder(512);
            builder.Append("{\"embeds\":[{");
            builder.Append("\"title\":");
            AppendJsonString(builder, Apply(style.Title, data));
            builder.Append(",\"description\":");
            AppendJsonString(builder, Apply(style.Description, data));
            builder.Append(",\"color\":");
            builder.Append(style.Color.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"footer\":{\"text\":");
            AppendJsonString(builder, Apply(style.Footer, data));
            builder.Append("},\"fields\":[");
            AppendField(builder, "Name", data.Name, true, true);
            AppendField(builder, "Color Code", data.ColorCode, true, false);
            AppendField(builder, "Room ID", data.RoomId, true, false);
            AppendField(builder, "Map:", data.Map, true, false);
            AppendField(builder, "Gamemode", data.Gamemode, true, false);
            AppendField(builder, "Region", data.Region, true, false);
            AppendField(builder, "Players", data.Players, true, false);
            builder.Append("]}]}");
            return builder.ToString();
        }

        private static void AppendField(StringBuilder builder, string name, string value, bool inline, bool first)
        {
            if (!first)
                builder.Append(',');
            builder.Append("{\"name\":");
            AppendJsonString(builder, name);
            builder.Append(",\"value\":");
            AppendJsonString(builder, value);
            builder.Append(",\"inline\":");
            builder.Append(inline ? "true" : "false");
            builder.Append('}');
        }

        private static string Apply(string template, EventData data)
        {
            string value = template ?? string.Empty;
            value = value.Replace("{name}", data.Name);
            value = value.Replace("{color}", data.ColorCode);
            value = value.Replace("{room}", data.RoomId);
            value = value.Replace("{map}", data.Map);
            value = value.Replace("{gamemode}", data.Gamemode);
            value = value.Replace("{region}", data.Region);
            value = value.Replace("{players}", data.Players);
            value = value.Replace("{time}", data.Time);
            return value;
        }

        private static void AppendJsonString(StringBuilder builder, string value)
        {
            string text = value ?? string.Empty;
            builder.Append('"');
            foreach (char character in text)
            {
                if (character == '"')
                    builder.Append("\\\"");
                else if (character == '\\')
                    builder.Append("\\\\");
                else if (character == '\n')
                    builder.Append("\\n");
                else if (character == '\r')
                    builder.Append("\\r");
                else if (character == '\t')
                    builder.Append("\\t");
                else if (character < ' ')
                    builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                else
                    builder.Append(character);
            }
            builder.Append('"');
        }

        private void RebuildGui()
        {
            if (_black == null)
            {
                _black = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _black.SetPixel(0, 0, new Color(0f, 0f, 0f, 1f));
                _black.Apply();
            }

            _overlayText = new GUIStyle
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Max(18, Mathf.RoundToInt(Screen.height * 0.035f)),
                wordWrap = true,
                normal = new GUIStyleState
                {
                    textColor = Color.white
                }
            };
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            if (_black != null)
                Destroy(_black);
        }
    }
}
