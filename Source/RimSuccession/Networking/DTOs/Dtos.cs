using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace RimSuccession.Networking.DTOs
{
    // Request DTOs

    [DataContract]
    public class CreateRoomRequest
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "playerName")] public string PlayerName;
        [DataMember(Name = "password", EmitDefaultValue = false)] public string Password;
        [DataMember(Name = "settings", EmitDefaultValue = false)] public RoomSettings Settings;
    }

    [DataContract]
    public class JoinRoomRequest
    {
        [DataMember(Name = "playerName")] public string PlayerName;
        [DataMember(Name = "password", EmitDefaultValue = false)] public string Password;
    }

    [DataContract]
    public class EventsRequest
    {
        [DataMember(Name = "turnId", EmitDefaultValue = false)] public string TurnId;
        [DataMember(Name = "events")] public List<EventItem> Events;
    }

    [DataContract]
    public class EventItem
    {
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "payload")] public object Payload;
    }

    // Response DTOs

    [DataContract]
    public class CreateRoomResponse
    {
        [DataMember(Name = "roomId")] public string RoomId;
        [DataMember(Name = "roomCode")] public string RoomCode;
        [DataMember(Name = "playerToken")] public string PlayerToken;
        [DataMember(Name = "playerId")] public string PlayerId;
    }

    [DataContract]
    public class JoinRoomResponse
    {
        [DataMember(Name = "roomId")] public string RoomId;
        [DataMember(Name = "playerToken")] public string PlayerToken;
        [DataMember(Name = "playerId")] public string PlayerId;
    }

    [DataContract]
    public class RoomInfoResponse
    {
        [DataMember(Name = "room")] public RoomDto Room;
        [DataMember(Name = "players")] public List<PlayerDto> Players;
        [DataMember(Name = "currentTurn")] public TurnDto CurrentTurn;
        [DataMember(Name = "online")] public List<string> Online;
        [DataMember(Name = "hasPassword")] public bool HasPassword;
    }

    [DataContract]
    public class TurnResponse
    {
        [DataMember(Name = "turn")] public TurnDto Turn;
        [DataMember(Name = "playerName")] public string PlayerName;
    }

    [DataContract]
    public class StartGameResponse
    {
        [DataMember(Name = "turnId")] public string TurnId;
        [DataMember(Name = "playerId")] public string PlayerId;
    }

    [DataContract]
    public class UploadSaveResponse
    {
        [DataMember(Name = "saveSize")] public long SaveSize;
        [DataMember(Name = "saveHash")] public string SaveHash;
    }

    // Shared DTOs

    [DataContract]
    public class RoomDto
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "code")] public string Code;
        [DataMember(Name = "state")] public string State;
        [DataMember(Name = "settings")] public string Settings;
    }

    [DataContract]
    public class PlayerDto
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "turnOrder")] public int TurnOrder;
        [DataMember(Name = "isHost")] public bool IsHost;
    }

    [DataContract]
    public class TurnDto
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "roomId")] public string RoomId;
        [DataMember(Name = "playerId")] public string PlayerId;
        [DataMember(Name = "turnNumber")] public int TurnNumber;
        [DataMember(Name = "state")] public string State;
        [DataMember(Name = "startedAt", EmitDefaultValue = false)] public DateTime? StartedAt;
        [DataMember(Name = "completedAt", EmitDefaultValue = false)] public DateTime? CompletedAt;
        [DataMember(Name = "deadline", EmitDefaultValue = false)] public DateTime? Deadline;
    }

    [DataContract]
    public class RoomSettings
    {
        [DataMember(Name = "turnLengthDays")] public int TurnLengthDays = 15;
        [DataMember(Name = "maxPlayers")] public int MaxPlayers = 8;
        [DataMember(Name = "modList", EmitDefaultValue = false)] public List<string> ModList;
    }

    // WebSocket message envelope

    [DataContract]
    public class ServerMessage
    {
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "payload", EmitDefaultValue = false)] public object Payload;
    }

    [DataContract]
    public class ChatPayload
    {
        [DataMember(Name = "playerId")] public string PlayerId;
        [DataMember(Name = "playerName")] public string PlayerName;
        [DataMember(Name = "content")] public string Content;
    }
}
