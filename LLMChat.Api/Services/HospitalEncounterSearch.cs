using System.Text.Json;
using LLMChat.Api.Endpoints;
using Npgsql;
using Pgvector;

namespace LLMChat.Api.Services;

internal sealed class HospitalEncounterSearch(EmbeddingService embeddings, NpgsqlDataSource dataSource)
{
    public async Task<HospitalSearchResponse> SearchAsync(string presentation, bool syntheticOnly, CancellationToken cancellationToken)
    {
        var embedding = await embeddings.GenerateAsync(presentation, cancellationToken);
        KnowledgeVectorStore.ValidateEmbedding(embedding);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT k.encounter_id, k.retrieval_text, k.case_data::text,
                1 - (k.embedding <=> @embedding) AS similarity
            FROM hospital.encounter_knowledge k
            JOIN hospital.encounter_knowledge_source s ON s.encounter_id = k.encounter_id
            JOIN hospital.encounters e ON e.id = k.encounter_id
            WHERE k.embedding_model = @model
                AND k.retrieval_text = s.retrieval_text AND k.case_data = s.case_data
                AND (NOT @synthetic_only OR e.encounter_number LIKE 'HOSP-DEMO-E-%')
            ORDER BY k.embedding <=> @embedding, k.encounter_id
            LIMIT 5
            """, connection);
        command.Parameters.AddWithValue("embedding", new Vector(embedding.Vector));
        command.Parameters.AddWithValue("model", embeddings.Model);
        command.Parameters.AddWithValue("synthetic_only", syntheticOnly);
        var matches = new List<HospitalEncounterMatch>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            using var document = JsonDocument.Parse(reader.GetString(2));
            matches.Add(new HospitalEncounterMatch(reader.GetInt64(0), reader.GetString(1),
                document.RootElement.Clone(), reader.GetDouble(3)));
        }
        if (matches.Count == 0)
            throw new ChatFailureException(503, "No current hospital encounter embeddings are available for the configured model. Run the hospital indexer.");
        return new HospitalSearchResponse(embeddings.Model, matches);
    }
}
