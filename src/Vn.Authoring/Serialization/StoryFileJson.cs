using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Vn.Authoring.Model;
using Vn.Authoring.Strings;

namespace Vn.Authoring.Serialization;

/// <summary>StoryFile 하나와 그 파일이 소유하는 노드를 결정적으로 직렬화한다.</summary>
public static class StoryFileJson
{
    // 작가용 요소가 있는 판만 4로 쓴다. 3만 아는 편집기가 새 요소를 버리고 저장하지 못하게 한다.
    public const int CurrentFormatVersion = 4;
    private const int NarrativeVersion = 3;

    private static readonly JsonSerializerOptions ItemOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public const string FileExtension = ".vnstory.json";

    public static string Write(StoryFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        ValidateNodeIds(file);
        return JsonSupport.ToDeterministicText(WriteObject(file));
    }

    public static StoryFile Read(string json)
    {
        JsonObject root = JsonSupport.ParseObject(json, "StoryFile");
        int version = JsonSupport.RequiredInt(root["formatVersion"], "formatVersion");

        if (version is not (NarrativeVersion or CurrentFormatVersion) ||
            (version == CurrentFormatVersion) != root.ContainsKey("boardItems"))
        {
            throw new InvalidDataException(
                string.Format(Msg.File_StoryFileFormatVersionIsnT, version, CurrentFormatVersion));
        }

        return ReadObject(root);
    }

    internal static JsonObject WriteObject(StoryFile file)
    {
        var nodes = new JsonArray();
        foreach (StoryNode node in file.Nodes)
        {
            nodes.Add(StoryNodeJson.Write(node));
        }

        BoardItem.Validate(file, file.BoardItems);
        var root = new JsonObject
        {
            ["formatVersion"] = file.BoardItems.Count == 0 ? NarrativeVersion : CurrentFormatVersion,
            ["fileId"] = file.Id,
            ["name"] = file.Name,
            ["nodes"] = nodes
        };
        if (file.BoardItems.Count > 0)
        {
            root["boardItems"] = JsonSerializer.SerializeToNode(file.BoardItems, ItemOptions);
        }

        return root;
    }

    internal static StoryFile ReadObject(JsonObject root)
    {
        if (root["nodes"] is not JsonArray nodes)
        {
            throw new InvalidDataException(Msg.File_StoryFileHasNoNodesArray);
        }

        string id = JsonSupport.RequiredText(root["fileId"], Msg.File_FileIdOfStoryFile);
        string name = JsonSupport.RequiredText(root["name"], string.Format(Msg.File_NameOfStoryFile, id));
        var file = new StoryFile(id, name);
        HashSet<string> nodeIds = new(StringComparer.Ordinal);

        foreach (JsonObject nodeJson in JsonSupport.Objects(nodes, string.Format(Msg.File_NodesOfStoryFile, id)))
        {
            StoryNode node = StoryNodeJson.Read(nodeJson);

            if (!nodeIds.Add(node.Id))
            {
                throw new InvalidDataException(string.Format(Msg.File_NodeIdIsDuplicatedWithin, id, node.Id));
            }

            file.Nodes.Add(node);
        }

        if (root.TryGetPropertyValue("boardItems", out JsonNode? items))
        {
            try
            {
                if (items is not JsonArray { Count: > 0 })
                {
                    throw new InvalidDataException(string.Format(Msg.File_InvalidBoardItem, name));
                }

                file.BoardItems.AddRange(items.Deserialize<List<BoardItem>>(ItemOptions)!);
                BoardItem.Validate(file, file.BoardItems);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException(string.Format(Msg.File_InvalidBoardItem, name), error);
            }
        }

        return file;
    }

    private static void ValidateNodeIds(StoryFile file)
    {
        HashSet<string> nodeIds = new(StringComparer.Ordinal);
        foreach (StoryNode node in file.Nodes)
        {
            if (!nodeIds.Add(node.Id))
            {
                throw new InvalidDataException(
                    string.Format(Msg.File_NodeIdIsDuplicatedWithin, file.Id, node.Id));
            }
        }
    }
}
