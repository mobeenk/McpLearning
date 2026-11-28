BEGIN;

-- Run 002_hospital_outpatient.sql first and enable the pgvector extension.
CREATE TABLE IF NOT EXISTS hospital.encounter_knowledge (
	encounter_id bigint PRIMARY KEY REFERENCES hospital.encounters(id),
	retrieval_text text NOT NULL,
	case_data jsonb NOT NULL,
	embedding vector(1024) NOT NULL,
	embedding_model text NOT NULL,
	content_hash text NOT NULL,
	indexed_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_encounter_knowledge_embedding
	ON hospital.encounter_knowledge USING hnsw (embedding vector_cosine_ops);

CREATE OR REPLACE VIEW hospital.encounter_knowledge_source AS
SELECT
	e.id AS encounter_id,
	concat_ws(
		E'\n',
		'Age: ' || extract(year FROM age(e.started_at::date, p.date_of_birth))::text,
		'Sex: ' || p.sex,
		'Complaints: ' || complaints.summary,
		'Vital signs: ' || vitals.data::text
	) AS retrieval_text,
	jsonb_build_object(
		'age', extract(year FROM age(e.started_at::date, p.date_of_birth)),
		'sex', p.sex,
		'complaints', complaints.data,
		'vital_signs', vitals.data,
		'diagnoses', diagnoses.data,
		'prescriptions', prescriptions.data
	) AS case_data
FROM hospital.encounters e
JOIN hospital.patients p ON p.id = e.patient_id
CROSS JOIN LATERAL (
	SELECT
		string_agg(description, '; ' ORDER BY is_chief DESC, id) AS summary,
		coalesce(jsonb_agg(
			jsonb_build_object(
				'description', description,
				'is_chief', is_chief,
				'duration', duration_description,
				'severity_score', severity_score
			) ORDER BY is_chief DESC, id
		), '[]'::jsonb) AS data
	FROM hospital.encounter_complaints
	WHERE encounter_id = e.id
) complaints
CROSS JOIN LATERAL (
	SELECT coalesce(jsonb_agg(
		jsonb_build_object(
			'temperature_celsius', v.temperature_celsius,
			'systolic_bp_mmhg', v.systolic_bp_mmhg,
			'diastolic_bp_mmhg', v.diastolic_bp_mmhg,
			'heart_rate_bpm', v.heart_rate_bpm,
			'respiratory_rate_per_minute', v.respiratory_rate_per_minute,
			'oxygen_saturation_percent', v.oxygen_saturation_percent,
			'weight_kg', v.weight_kg,
			'height_cm', v.height_cm,
			'pain_score', v.pain_score
		) ORDER BY v.measured_at, v.id
	), '[]'::jsonb) AS data
	FROM hospital.encounter_vital_signs v
	WHERE v.encounter_id = e.id
) vitals
CROSS JOIN LATERAL (
	SELECT coalesce(jsonb_agg(
		jsonb_build_object(
			'description', description,
			'code_system', code_system,
			'code', diagnosis_code,
			'status', clinical_status,
			'is_primary', is_primary
		) ORDER BY is_primary DESC, id
	), '[]'::jsonb) AS data
	FROM hospital.encounter_diagnoses
	WHERE encounter_id = e.id
) diagnoses
CROSS JOIN LATERAL (
	SELECT coalesce(jsonb_agg(
		jsonb_build_object(
			'status', rx.status,
			'items', (
				SELECT coalesce(jsonb_agg(
					jsonb_build_object(
						'medication_name', item.medication_name,
						'strength', item.strength,
						'dose', item.dose,
						'route', item.route,
						'frequency', item.frequency,
						'duration_days', item.duration_days,
						'quantity', item.quantity,
						'quantity_unit', item.quantity_unit,
						'refills', item.refills,
						'instructions', item.instructions
					) ORDER BY item.id
				), '[]'::jsonb)
				FROM hospital.prescription_items item
				WHERE item.prescription_id = rx.id
			)
		) ORDER BY rx.id
	), '[]'::jsonb) AS data
	FROM hospital.prescriptions rx
	WHERE rx.encounter_id = e.id AND rx.status = 'issued'
) prescriptions
WHERE e.status = 'completed';

COMMIT;
