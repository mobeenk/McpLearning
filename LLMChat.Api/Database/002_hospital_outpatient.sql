BEGIN;

CREATE SCHEMA IF NOT EXISTS hospital;

CREATE TABLE IF NOT EXISTS hospital.patients (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	medical_record_number text NOT NULL UNIQUE CHECK (btrim(medical_record_number) <> ''),
	given_name text NOT NULL CHECK (btrim(given_name) <> ''),
	family_name text NOT NULL CHECK (btrim(family_name) <> ''),
	date_of_birth date NOT NULL,
	sex text NOT NULL CHECK (sex IN ('female', 'male', 'other', 'unknown')),
	phone text,
	email text,
	address text,
	created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS hospital.doctors (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	license_number text NOT NULL UNIQUE CHECK (btrim(license_number) <> ''),
	given_name text NOT NULL CHECK (btrim(given_name) <> ''),
	family_name text NOT NULL CHECK (btrim(family_name) <> ''),
	specialty text NOT NULL CHECK (btrim(specialty) <> ''),
	phone text,
	email text,
	is_active boolean NOT NULL DEFAULT true,
	created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS hospital.encounters (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	encounter_number text NOT NULL UNIQUE CHECK (btrim(encounter_number) <> ''),
	patient_id bigint NOT NULL REFERENCES hospital.patients(id),
	doctor_id bigint NOT NULL REFERENCES hospital.doctors(id),
	status text NOT NULL DEFAULT 'scheduled'
		CHECK (status IN ('scheduled', 'in_progress', 'completed', 'cancelled')),
	scheduled_at timestamptz,
	started_at timestamptz,
	ended_at timestamptz,
	notes text,
	created_at timestamptz NOT NULL DEFAULT now(),
	CHECK (ended_at IS NULL OR (started_at IS NOT NULL AND ended_at >= started_at)),
	CHECK (status <> 'in_progress' OR (started_at IS NOT NULL AND ended_at IS NULL)),
	CHECK (status <> 'completed' OR (started_at IS NOT NULL AND ended_at IS NOT NULL))
);

CREATE TABLE IF NOT EXISTS hospital.encounter_complaints (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	encounter_id bigint NOT NULL REFERENCES hospital.encounters(id),
	description text NOT NULL CHECK (btrim(description) <> ''),
	is_chief boolean NOT NULL DEFAULT false,
	onset_at timestamptz,
	duration_description text,
	severity_score smallint CHECK (severity_score BETWEEN 0 AND 10),
	recorded_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS hospital.encounter_diagnoses (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	encounter_id bigint NOT NULL REFERENCES hospital.encounters(id),
	doctor_id bigint NOT NULL REFERENCES hospital.doctors(id),
	description text NOT NULL CHECK (btrim(description) <> ''),
	code_system text CHECK (btrim(code_system) <> ''),
	diagnosis_code text CHECK (btrim(diagnosis_code) <> ''),
	clinical_status text NOT NULL DEFAULT 'provisional'
		CHECK (clinical_status IN ('provisional', 'confirmed', 'ruled_out')),
	is_primary boolean NOT NULL DEFAULT false,
	notes text,
	diagnosed_at timestamptz NOT NULL DEFAULT now(),
	CHECK ((code_system IS NULL) = (diagnosis_code IS NULL))
);

CREATE TABLE IF NOT EXISTS hospital.prescriptions (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	encounter_id bigint NOT NULL REFERENCES hospital.encounters(id),
	doctor_id bigint NOT NULL REFERENCES hospital.doctors(id),
	status text NOT NULL DEFAULT 'draft'
		CHECK (status IN ('draft', 'issued', 'cancelled')),
	prescribed_at timestamptz NOT NULL DEFAULT now(),
	notes text
);

CREATE TABLE IF NOT EXISTS hospital.prescription_items (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	prescription_id bigint NOT NULL REFERENCES hospital.prescriptions(id),
	medication_name text NOT NULL CHECK (btrim(medication_name) <> ''),
	strength text NOT NULL CHECK (btrim(strength) <> ''),
	dose text NOT NULL CHECK (btrim(dose) <> ''),
	route text NOT NULL CHECK (btrim(route) <> ''),
	frequency text NOT NULL CHECK (btrim(frequency) <> ''),
	duration_days integer CHECK (duration_days > 0),
	quantity numeric(12, 3) CHECK (quantity > 0 AND quantity <> 'NaN'::numeric),
	quantity_unit text CHECK (btrim(quantity_unit) <> ''),
	refills integer NOT NULL DEFAULT 0 CHECK (refills >= 0),
	starts_on date,
	ends_on date,
	instructions text,
	CHECK ((quantity IS NULL) = (quantity_unit IS NULL)),
	CHECK (ends_on IS NULL OR (starts_on IS NOT NULL AND ends_on >= starts_on))
);

CREATE TABLE IF NOT EXISTS hospital.encounter_vital_signs (
	id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
	encounter_id bigint NOT NULL REFERENCES hospital.encounters(id),
	measured_at timestamptz NOT NULL DEFAULT now(),
	temperature_celsius numeric(5, 2) CHECK (temperature_celsius > 0 AND temperature_celsius < 100),
	systolic_bp_mmhg smallint CHECK (systolic_bp_mmhg > 0),
	diastolic_bp_mmhg smallint CHECK (diastolic_bp_mmhg > 0),
	heart_rate_bpm smallint CHECK (heart_rate_bpm > 0),
	respiratory_rate_per_minute smallint CHECK (respiratory_rate_per_minute > 0),
	oxygen_saturation_percent numeric(5, 2) CHECK (oxygen_saturation_percent BETWEEN 0 AND 100),
	weight_kg numeric(7, 3) CHECK (weight_kg > 0 AND weight_kg <> 'NaN'::numeric),
	height_cm numeric(6, 2) CHECK (height_cm > 0 AND height_cm <> 'NaN'::numeric),
	pain_score smallint CHECK (pain_score BETWEEN 0 AND 10),
	notes text,
	CHECK ((systolic_bp_mmhg IS NULL) = (diastolic_bp_mmhg IS NULL)),
	CHECK (num_nonnulls(temperature_celsius, systolic_bp_mmhg, diastolic_bp_mmhg,
		heart_rate_bpm, respiratory_rate_per_minute, oxygen_saturation_percent,
		weight_kg, height_cm, pain_score) > 0)
);

CREATE INDEX IF NOT EXISTS ix_encounters_patient ON hospital.encounters(patient_id, created_at DESC);
CREATE INDEX IF NOT EXISTS ix_encounters_doctor_schedule ON hospital.encounters(doctor_id, scheduled_at);
CREATE INDEX IF NOT EXISTS ix_complaints_encounter ON hospital.encounter_complaints(encounter_id);
CREATE UNIQUE INDEX IF NOT EXISTS ux_complaints_chief
	ON hospital.encounter_complaints(encounter_id) WHERE is_chief;
CREATE INDEX IF NOT EXISTS ix_diagnoses_encounter ON hospital.encounter_diagnoses(encounter_id);
CREATE INDEX IF NOT EXISTS ix_diagnoses_doctor ON hospital.encounter_diagnoses(doctor_id);
CREATE UNIQUE INDEX IF NOT EXISTS ux_diagnoses_primary
	ON hospital.encounter_diagnoses(encounter_id) WHERE is_primary AND clinical_status <> 'ruled_out';
CREATE INDEX IF NOT EXISTS ix_prescriptions_encounter ON hospital.prescriptions(encounter_id);
CREATE INDEX IF NOT EXISTS ix_prescriptions_doctor ON hospital.prescriptions(doctor_id);
CREATE INDEX IF NOT EXISTS ix_prescription_items_prescription ON hospital.prescription_items(prescription_id);
CREATE INDEX IF NOT EXISTS ix_vitals_encounter ON hospital.encounter_vital_signs(encounter_id, measured_at DESC);




CREATE TABLE hospital.encounter_knowledge (
    encounter_id bigint PRIMARY KEY
        REFERENCES hospital.encounters(id),

    retrieval_text text NOT NULL,
    case_data jsonb NOT NULL,

    embedding vector(1024) NOT NULL,
    embedding_model text NOT NULL,
    content_hash text NOT NULL,

    indexed_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX ix_encounter_knowledge_embedding
ON hospital.encounter_knowledge
USING hnsw (embedding vector_cosine_ops);

COMMIT;
