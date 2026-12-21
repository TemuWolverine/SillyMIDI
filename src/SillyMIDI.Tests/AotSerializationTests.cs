using System.Text.Json;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Messages;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Auth;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.Responses;
using SillyMIDI.Services;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class AotSerializationTests
{
    [Fact]
    public void ReflectionSerialization_IsDisabled()
    {
        Assert.False(JsonSerializer.IsReflectionEnabledByDefault);
    }

    [Fact]
    public void MusicAssistantJsonContext_ResolvesAndDeserializesCoreTypes_WithoutReflection()
    {
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AuthUser)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(User)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(BaseEventResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(PlayerEventResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AlbumsResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AuthResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(List<Player>)));

        var authUser = JsonSerializer.Deserialize(
            """{"success":true,"access_token":"tok","user":{"username":"paul","display_name":"Paul"}}""",
            MusicAssistantJsonContext.Default.AuthUser);
        Assert.NotNull(authUser);
        Assert.True(authUser!.Success);
        Assert.Equal("tok", authUser.AccessToken);
        Assert.Equal("Paul", authUser.User?.DisplayName);

        var user = JsonSerializer.Deserialize(
            """{"username":"paul","display_name":"Paul"}""",
            MusicAssistantJsonContext.Default.User);
        Assert.Equal("paul", user?.Username);

        var baseEvent = JsonSerializer.Deserialize(
            """{"event":"player_updated","object_id":"p1"}""",
            MusicAssistantJsonContext.Default.BaseEventResponse);
        Assert.Equal(EventType.PlayerUpdated, baseEvent?.EventName);
        Assert.Equal("p1", baseEvent?.ObjectId);

        var playerEvent = JsonSerializer.Deserialize(
            """{"event":"player_updated","object_id":"p1","data":{"player_id":"p1","display_name":"Bedroom","available":true,"playback_state":"paused"}}""",
            MusicAssistantJsonContext.Default.PlayerEventResponse);
        Assert.Equal("Bedroom", playerEvent?.Data?.DisplayName);

        var albumsResponse = JsonSerializer.Deserialize(
            """{"message_id":"1","result":[{"item_id":"1","name":"Test Album","media_type":"album","favorite":false}]}""",
            MusicAssistantJsonContext.Default.AlbumsResponse);
        Assert.Single(albumsResponse!.Result!);

        var authResponse = JsonSerializer.Deserialize(
            """{"message_id":"2","result":{"success":true,"access_token":"ws-tok"}}""",
            MusicAssistantJsonContext.Default.AuthResponse);
        Assert.True(authResponse!.Result!.Success);

        var players = JsonSerializer.Deserialize(
            """[{"player_id":"p1","display_name":"Kitchen","available":true}]""",
            MusicAssistantJsonContext.Default.ListPlayer);
        Assert.Single(players!);
    }

    [Theory]
    [InlineData("301.133", 301.133)]
    [InlineData("301", 301)]
    public void StreamDetails_Duration_AcceptsNumberValues(string durationJson, double expected)
    {
        var streamDetails = JsonSerializer.Deserialize(
            $$"""{"provider":"tidal","item_id":"77610757","duration":{{durationJson}}}""",
            MusicAssistantJsonContext.Default.Streamdetails);

        Assert.Equal(expected, streamDetails?.Duration);
    }

    [Fact]
    public void StreamDetails_Duration_AcceptsNull()
    {
        var streamDetails = JsonSerializer.Deserialize(
            """{"provider":"tidal","item_id":"77610757","duration":null}""",
            MusicAssistantJsonContext.Default.Streamdetails);

        Assert.Null(streamDetails?.Duration);
    }

    [Fact]
    public void Message_ToJson_SerializesTypedArgs_WithoutReflection()
    {
        var msg = new Message(Commands.PlayerQueuesPlayMedia)
            .AddRequired("queue_id", "q1")
            .Add("media", new[] { "library://track/1" }, MusicAssistantJsonContext.Default.StringArray)
            .Add("radio_mode", true)
            .Add("limit", 25)
            .Add("repeat_mode", RepeatMode.All, MusicAssistantJsonContext.Default.RepeatMode)
            .Add("order_by", OrderBy.name, MusicAssistantJsonContext.Default.OrderBy);

        var json = msg.ToJson();
        Assert.Contains("\"queue_id\":\"q1\"", json);
        Assert.Contains("\"library://track/1\"", json);
        Assert.Contains("\"radio_mode\":true", json);
        Assert.Contains("\"limit\":25", json);
    }

    [Fact]
    public void TopItemResultListResponse_Deserializes_WithoutReflection()
    {
        const string json = """
            {
              "message_id": "42",
              "result": [
                {
                  "play_count": 17,
                  "item": {
                    "item_id": "a1",
                    "provider": "library",
                    "name": "Animals",
                    "media_type": "album",
                    "year": 1977,
                    "artists": [{ "item_id": "ar1", "provider": "library", "name": "Pink Floyd" }]
                  }
                }
              ]
            }
            """;

        var response = JsonSerializer.Deserialize(json, MusicAssistantJsonContext.Default.TopItemResultListResponse);
        Assert.NotNull(response?.Result);
        var top = Assert.Single(response!.Result!);
        Assert.Equal(17, top.PlayCount);
        Assert.Equal("Animals", top.Item?.Name);
        Assert.Equal(MediaType.Album, top.Item?.MediaType);
        Assert.Equal(1977, top.Item?.Year);
        Assert.True(top.Item?.AdditionalProperties?.ContainsKey("artists"));
    }

    [Fact]
    public void ParseRecommendationItems_DeserializesValidItems_AndSkipsMalformedElements_WithoutReflection()
    {
        const string json = """
            [
              {"item_id": "t1", "provider": "library", "name": "Valid Track", "media_type": "track", "artists": [{"name": "Artist 1"}]},
              "not-an-object",
              {"item_id": 12345, "name": "Wrong Type"},
              {"item_id": "a1", "provider": "library", "name": "Valid Album", "media_type": "album"}
            ]
            """;

        var elements = JsonSerializer.Deserialize(json, MusicAssistantJsonContext.Default.ListJsonElement);
        var items = MusicAssistantService.ParseRecommendationItems(elements);

        Assert.Equal(2, items.Count);
        Assert.Equal("Valid Track", items[0].Name);
        Assert.Equal(MediaType.Track, items[0].MediaType);
        Assert.Equal("Valid Album", items[1].Name);
        Assert.Equal(MediaType.Album, items[1].MediaType);
    }
}
