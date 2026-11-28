-- Read-only smoke test: use the first current indexed encounter as the query.
-- This is synthetic demo data, not a medical diagnostic tool.
WITH current_cases AS (
	SELECT k.encounter_id, k.embedding, k.embedding_model, k.retrieval_text, k.case_data
	FROM hospital.encounter_knowledge k
	JOIN hospital.encounter_knowledge_source s ON s.encounter_id = k.encounter_id
	WHERE k.retrieval_text = s.retrieval_text AND k.case_data = s.case_data
), query_case AS (
	SELECT * FROM current_cases ORDER BY encounter_id LIMIT 1
)
SELECT
	q.encounter_id AS query_encounter_id,
	q.retrieval_text AS query_presentation,
	candidate.encounter_id AS match_encounter_id,
	candidate.retrieval_text AS match_presentation,
	candidate.case_data->'diagnoses' AS match_diagnoses,
	1 - (candidate.embedding <=> q.embedding) AS cosine_similarity
FROM query_case q
JOIN current_cases candidate ON candidate.embedding_model = q.embedding_model
	AND candidate.encounter_id <> q.encounter_id
ORDER BY candidate.embedding <=> q.embedding, candidate.encounter_id
LIMIT 5;
