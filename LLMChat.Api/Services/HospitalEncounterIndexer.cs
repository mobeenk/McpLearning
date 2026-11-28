using System.Security.Cryptography;
using System.Text;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace LLMChat.Api.Services;

internal sealed class HospitalEncounterIndexer(
    NpgsqlDataSource dataSource, EmbeddingService embeddings, ILogger<HospitalEncounterIndexer> logger)
{
    public async Task IndexAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var acquireLock = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(212601117, 3)", connection, transaction))
        {
            if (await acquireLock.ExecuteScalarAsync(cancellationToken) is not true)
                throw new InvalidOperationException("Another hospital encounter indexing operation is already running.");
        }

        var sources = new List<EncounterSource>();
        await using (var query = new NpgsqlCommand("""
            SELECT s.encounter_id, s.retrieval_text, s.case_data::text, k.content_hash, k.embedding_model
            FROM hospital.encounter_knowledge_source s
            LEFT JOIN hospital.encounter_knowledge k ON k.encounter_id = s.encounter_id
            ORDER BY s.encounter_id
            """, connection, transaction))
        await using (var reader = await query.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                sources.Add(new EncounterSource(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        int updated = 0;
        int unchanged = 0;
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string hash = Hash(source.RetrievalText, source.CaseData);
            if (source.StoredHash == hash && source.StoredModel == embeddings.Model)
            {
                unchanged++;
                continue;
            }

            var embedding = await embeddings.GenerateAsync(source.RetrievalText, cancellationToken);
            KnowledgeVectorStore.ValidateEmbedding(embedding);
            await using var upsert = new NpgsqlCommand("""
                INSERT INTO hospital.encounter_knowledge
                    (encounter_id, retrieval_text, case_data, embedding, embedding_model, content_hash, indexed_at)
                SELECT s.encounter_id, s.retrieval_text, s.case_data, @embedding, @model, @hash, now()
                FROM hospital.encounter_knowledge_source s
                WHERE s.encounter_id = @id AND s.retrieval_text = @text AND s.case_data = @case_data
                ON CONFLICT (encounter_id) DO UPDATE SET
                    retrieval_text = EXCLUDED.retrieval_text, case_data = EXCLUDED.case_data,
                    embedding = EXCLUDED.embedding, embedding_model = EXCLUDED.embedding_model,
                    content_hash = EXCLUDED.content_hash, indexed_at = EXCLUDED.indexed_at
                """, connection, transaction);
            upsert.Parameters.AddWithValue("id", source.Id);
            upsert.Parameters.AddWithValue("text", source.RetrievalText);
            upsert.Parameters.AddWithValue("case_data", NpgsqlDbType.Jsonb, source.CaseData);
            upsert.Parameters.AddWithValue("embedding", new Vector(embedding.Vector));
            upsert.Parameters.AddWithValue("model", embeddings.Model);
            upsert.Parameters.AddWithValue("hash", hash);
            if (await upsert.ExecuteNonQueryAsync(cancellationToken) != 1)
                throw new InvalidOperationException($"Encounter {source.Id} changed during indexing. No changes were saved; run the indexer again.");
            updated++;
            if (updated % 50 == 0)
                logger.LogInformation("Generated embeddings for {UpdatedCount} encounters; {UnchangedCount} unchanged.", updated, unchanged);
        }

        await using (var stale = new NpgsqlCommand("""
            SELECT count(*) FROM hospital.encounter_knowledge k
            WHERE NOT EXISTS (SELECT 1 FROM hospital.encounter_knowledge_source s WHERE s.encounter_id = k.encounter_id)
            """, connection, transaction))
        {
            long staleCount = (long)(await stale.ExecuteScalarAsync(cancellationToken))!;
            if (staleCount > 0)
                logger.LogWarning("{StaleCount} indexed encounters are no longer completed. They were not deleted; retrieval must exclude them.", staleCount);
        }
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Hospital encounter indexing complete: {UpdatedCount} updated, {UnchangedCount} unchanged.", updated, unchanged);
    }

    private static string Hash(string retrievalText, string caseData)
    {
        byte[] textBytes = Encoding.UTF8.GetBytes(retrievalText);
        byte[] caseBytes = Encoding.UTF8.GetBytes(caseData);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"hospital-encounter-v1:{textBytes.Length}:"));
        hash.AppendData(textBytes);
        hash.AppendData(caseBytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private sealed record EncounterSource(long Id, string RetrievalText, string CaseData, string? StoredHash, string? StoredModel);
}
