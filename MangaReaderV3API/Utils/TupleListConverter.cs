namespace MangaReaderAPI.Utils;

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

public class TupleListConverter : JsonConverter<List<(int, byte[])>>
{
    public override List<(int, byte[])> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected start of array");
        }

        var list = new List<(int, byte[])>();

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return list;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("Expected start of object");
            }

            int pageNumber = default;
            byte[]? thumbnailData = null;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    list.Add((pageNumber, thumbnailData ?? Array.Empty<byte>()));
                    break;
                }

                if (reader.TokenType != JsonTokenType.PropertyName)
                {
                    throw new JsonException();
                }

                string propertyName = reader.GetString() ?? string.Empty;
                reader.Read();

                switch (propertyName)
                {
                    case "Item1":
                        pageNumber = reader.GetInt32();
                        break;
                    case "Item2":
                        thumbnailData = reader.TokenType == JsonTokenType.Null ? null : JsonSerializer.Deserialize<byte[]>(ref reader, options);
                        break;
                }
            }
        }

        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<(int, byte[])> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();

        foreach (var (pageNumber, thumbnailData) in value)
        {
            writer.WriteStartObject();
            writer.WriteNumber("Item1", pageNumber);
            writer.WritePropertyName("Item2");
            JsonSerializer.Serialize(writer, thumbnailData, options);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}