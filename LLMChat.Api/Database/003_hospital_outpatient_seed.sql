BEGIN;

-- Synthetic development data: fictional people with clinically coherent adult outpatient scenarios.
-- Diagnoses use ICD-10-CM. Medication entries are examples for testing, not treatment advice.
DO $$
BEGIN
	IF EXISTS (SELECT 1 FROM hospital.patients WHERE medical_record_number LIKE 'HOSP-DEMO-%')
		OR EXISTS (SELECT 1 FROM hospital.doctors WHERE license_number LIKE 'HOSP-DEMO-%')
		OR EXISTS (SELECT 1 FROM hospital.encounters WHERE encounter_number LIKE 'HOSP-DEMO-%') THEN
		RAISE EXCEPTION 'HOSP-DEMO records already exist. Seed aborted without modifying existing data.';
	END IF;
END;
$$;

CREATE TEMP TABLE hospital_seed_scenarios (
	id integer PRIMARY KEY,
	name text NOT NULL,
	specialty text NOT NULL,
	sex text,
	min_age integer NOT NULL,
	max_age integer NOT NULL,
	chief_complaint text NOT NULL,
	secondary_complaint text NOT NULL,
	onset_days integer NOT NULL,
	duration_description text NOT NULL,
	severity_min integer NOT NULL,
	severity_max integer NOT NULL
) ON COMMIT DROP;

INSERT INTO hospital_seed_scenarios VALUES
	(1, 'Essential hypertension', 'Internal Medicine', NULL, 30, 85, 'Elevated home blood pressure readings for the past 3 months', 'Occasional morning headaches', 90, 'About 3 months', 1, 3),
	(2, 'Type 2 diabetes mellitus', 'Internal Medicine', NULL, 30, 75, 'Increased thirst and frequent urination', 'Fatigue and gradual weight change', 60, 'About 2 months', 2, 4),
	(3, 'Acute upper respiratory infection', 'Family Medicine', NULL, 18, 85, 'Runny nose, nasal congestion, and mild sore throat', 'Dry cough', 3, '3 days', 2, 4),
	(4, 'Streptococcal pharyngitis', 'Family Medicine', NULL, 18, 40, 'Severe sore throat with painful swallowing', 'Fever without cough', 2, '2 days', 5, 7),
	(5, 'Acute cystitis', 'Family Medicine', 'female', 18, 64, 'Burning pain during urination', 'Urinary frequency and urgency', 2, '2 days', 3, 5),
	(6, 'Community-acquired pneumonia', 'Family Medicine', NULL, 18, 64, 'Productive cough with fever', 'Shortness of breath on exertion', 4, '4 days', 3, 5),
	(7, 'Migraine without aura', 'Family Medicine', NULL, 18, 50, 'Throbbing one-sided headache', 'Nausea and sensitivity to light', 1, 'Since yesterday', 6, 8),
	(8, 'Acute low back pain', 'Family Medicine', NULL, 18, 60, 'Lower back pain after lifting a heavy object', 'Pain worsens with bending, without leg weakness or numbness', 3, '3 days', 5, 7),
	(9, 'Allergic rhinitis', 'Family Medicine', NULL, 18, 65, 'Recurrent sneezing and nasal congestion', 'Itchy, watery eyes', 21, 'About 3 weeks', 2, 3),
	(10, 'Gastroesophageal reflux disease', 'Internal Medicine', NULL, 18, 85, 'Burning chest discomfort after meals', 'Sour taste in the mouth at night', 42, 'About 6 weeks', 3, 5),
	(11, 'Acute infectious gastroenteritis', 'Family Medicine', NULL, 18, 64, 'Watery diarrhea', 'Nausea with occasional vomiting', 1, 'Since yesterday', 4, 6),
	(12, 'Mild intermittent asthma', 'Family Medicine', NULL, 18, 50, 'Intermittent wheezing and chest tightness with exercise', 'Night-time cough less than twice a month', 30, 'About 1 month', 2, 4),
	(13, 'Iron deficiency anemia', 'Internal Medicine', 'female', 18, 50, 'Fatigue and reduced exercise tolerance', 'Shortness of breath on exertion', 60, 'About 2 months', 3, 5),
	(14, 'Primary hypothyroidism', 'Internal Medicine', NULL, 18, 64, 'Fatigue and cold intolerance', 'Constipation and dry skin', 90, 'About 3 months', 2, 4),
	(15, 'Hyperlipidemia', 'Internal Medicine', NULL, 40, 75, 'Follow-up for elevated cholesterol on routine screening', 'No chest pain; requests cardiovascular risk advice', 30, 'Identified 1 month ago', 0, 1),
	(16, 'Cellulitis of right lower leg', 'Family Medicine', NULL, 18, 75, 'Red, warm, painful swelling of the right lower leg', 'Low-grade fever', 2, '2 days', 5, 7);

CREATE TEMP TABLE hospital_seed_vital_profiles (
	scenario_id integer PRIMARY KEY REFERENCES hospital_seed_scenarios(id),
	temp_min numeric(4, 1) NOT NULL, temp_max numeric(4, 1) NOT NULL,
	systolic_min integer NOT NULL, systolic_max integer NOT NULL,
	diastolic_min integer NOT NULL, diastolic_max integer NOT NULL,
	heart_rate_min integer NOT NULL, heart_rate_max integer NOT NULL,
	respiratory_rate_min integer NOT NULL, respiratory_rate_max integer NOT NULL,
	spo2_min integer NOT NULL, spo2_max integer NOT NULL,
	pain_min integer NOT NULL, pain_max integer NOT NULL,
	bmi_min numeric(4, 1) NOT NULL, bmi_max numeric(4, 1) NOT NULL
) ON COMMIT DROP;

INSERT INTO hospital_seed_vital_profiles VALUES
	(1, 36.5, 37.1, 145, 165, 90, 102, 68, 88, 14, 18, 96, 99, 0, 2, 26, 33),
	(2, 36.5, 37.1, 120, 138, 72, 86, 70, 90, 14, 18, 96, 99, 0, 1, 29, 36),
	(3, 37.2, 38.0, 110, 130, 68, 82, 78, 96, 16, 20, 96, 99, 2, 4, 21, 29),
	(4, 38.3, 39.2, 108, 128, 66, 80, 92, 110, 16, 20, 97, 99, 5, 7, 20, 28),
	(5, 36.6, 37.4, 108, 128, 66, 80, 72, 90, 14, 18, 97, 99, 3, 5, 20, 29),
	(6, 38.1, 39.0, 110, 132, 68, 84, 96, 112, 20, 24, 93, 95, 3, 5, 21, 29),
	(7, 36.5, 37.1, 112, 132, 70, 84, 66, 88, 14, 18, 97, 99, 6, 8, 20, 28),
	(8, 36.5, 37.1, 112, 134, 70, 86, 70, 90, 14, 18, 97, 99, 5, 7, 22, 30),
	(9, 36.5, 37.1, 108, 128, 66, 80, 66, 84, 14, 18, 97, 99, 0, 1, 20, 28),
	(10, 36.5, 37.1, 112, 132, 70, 84, 66, 86, 14, 18, 97, 99, 2, 4, 24, 32),
	(11, 37.0, 37.9, 100, 118, 62, 76, 96, 110, 16, 20, 97, 99, 3, 5, 20, 28),
	(12, 36.5, 37.1, 108, 128, 66, 80, 78, 98, 16, 20, 95, 98, 0, 2, 20, 29),
	(13, 36.4, 37.0, 100, 118, 60, 74, 88, 104, 16, 20, 97, 99, 0, 1, 19, 26),
	(14, 36.0, 36.6, 112, 132, 72, 86, 54, 66, 12, 16, 97, 99, 0, 1, 26, 33),
	(15, 36.5, 37.1, 115, 135, 72, 86, 64, 84, 14, 18, 97, 99, 0, 1, 25, 32),
	(16, 37.6, 38.3, 110, 132, 68, 84, 86, 102, 16, 20, 97, 99, 5, 7, 23, 33);

CREATE TEMP TABLE hospital_seed_diagnoses (
	scenario_id integer NOT NULL REFERENCES hospital_seed_scenarios(id),
	is_primary boolean NOT NULL,
	description text NOT NULL,
	diagnosis_code text NOT NULL,
	note text NOT NULL,
	PRIMARY KEY (scenario_id, is_primary)
) ON COMMIT DROP;

INSERT INTO hospital_seed_diagnoses VALUES
	(1, true, 'Essential (primary) hypertension', 'I10', 'Elevated blood pressure confirmed on repeated readings.'),
	(1, false, 'Secondary hypertension, unspecified', 'I15.9', 'No clinical or laboratory features suggesting a secondary cause.'),
	(2, true, 'Type 2 diabetes mellitus without complications', 'E11.9', 'Confirmed by HbA1c of 7.4%.'),
	(2, false, 'Type 1 diabetes mellitus without complications', 'E10.9', 'Adult onset with a gradual course; ketosis absent.'),
	(3, true, 'Acute upper respiratory infection, unspecified', 'J06.9', 'Viral presentation; antibiotics not indicated.'),
	(3, false, 'Streptococcal pharyngitis', 'J02.0', 'Rapid streptococcal antigen test negative.'),
	(4, true, 'Streptococcal pharyngitis', 'J02.0', 'Rapid streptococcal antigen test positive.'),
	(4, false, 'Infectious mononucleosis, unspecified without complication', 'B27.90', 'Heterophile antibody test negative.'),
	(5, true, 'Acute cystitis without hematuria', 'N30.00', 'Urinalysis positive for leukocyte esterase and nitrite; no hematuria.'),
	(5, false, 'Acute pyelonephritis', 'N10', 'No flank pain, costovertebral angle tenderness, or fever.'),
	(6, true, 'Pneumonia, unspecified organism', 'J18.9', 'Chest X-ray shows a right lower lobe infiltrate; CRB-65 score 0.'),
	(6, false, 'Acute bronchitis, unspecified', 'J20.9', 'Focal infiltrate on chest X-ray supports pneumonia.'),
	(7, true, 'Migraine without aura, not intractable, without status migrainosus', 'G43.009', 'Typical migraine features with a normal neurological examination.'),
	(7, false, 'Tension-type headache, unspecified, not intractable', 'G44.209', 'Pulsating unilateral pain with nausea and photophobia favors migraine.'),
	(8, true, 'Low back pain, unspecified', 'M54.50', 'Mechanical pain without neurological deficit or red flags.'),
	(8, false, 'Radiculopathy, lumbar region', 'M54.16', 'No radiating leg pain, weakness, or sensory deficit.'),
	(9, true, 'Allergic rhinitis, unspecified', 'J30.9', 'Typical symptoms and nasal findings without infection.'),
	(9, false, 'Acute sinusitis, unspecified', 'J01.90', 'No facial pain, purulent discharge, or fever.'),
	(10, true, 'Gastro-esophageal reflux disease without esophagitis', 'K21.9', 'Typical reflux symptoms without alarm features.'),
	(10, false, 'Peptic ulcer, site unspecified, unspecified as acute or chronic, without hemorrhage or perforation', 'K27.9', 'No bleeding, anemia, weight loss, or epigastric tenderness.'),
	(11, true, 'Infectious gastroenteritis and colitis, unspecified', 'A09', 'Mild dehydration; tolerating oral fluids.'),
	(11, false, 'Acute appendicitis, unspecified', 'K35.80', 'No localized right lower quadrant tenderness or peritoneal signs.'),
	(12, true, 'Mild intermittent asthma, uncomplicated', 'J45.20', 'Reversible airflow obstruction on spirometry.'),
	(12, false, 'Acute bronchitis, unspecified', 'J20.9', 'Episodic exercise-related symptoms without infection.'),
	(13, true, 'Iron deficiency anemia, unspecified', 'D50.9', 'Low hemoglobin and ferritin on laboratory testing.'),
	(13, false, 'Hypothyroidism, unspecified', 'E03.9', 'TSH within the normal range.'),
	(14, true, 'Hypothyroidism, unspecified', 'E03.9', 'Elevated TSH with low free T4.'),
	(14, false, 'Iron deficiency anemia, unspecified', 'D50.9', 'Hemoglobin and ferritin within the normal range.'),
	(15, true, 'Hyperlipidemia, unspecified', 'E78.5', 'Elevated LDL cholesterol on fasting lipid panel.'),
	(15, false, 'Hypothyroidism, unspecified', 'E03.9', 'TSH within the normal range; no secondary cause identified.'),
	(16, true, 'Cellulitis of right lower limb', 'L03.115', 'Spreading erythema without abscess.'),
	(16, false, 'Acute embolism and thrombosis of unspecified deep veins of right lower extremity', 'I82.401', 'Venous duplex ultrasound negative.');

CREATE TEMP TABLE hospital_seed_medications (
	scenario_id integer NOT NULL REFERENCES hospital_seed_scenarios(id),
	item integer NOT NULL,
	medication_name text NOT NULL,
	strength text NOT NULL,
	dose text NOT NULL,
	route text NOT NULL,
	frequency text NOT NULL,
	duration_days integer NOT NULL,
	quantity numeric(12, 3) NOT NULL,
	quantity_unit text NOT NULL,
	refills integer NOT NULL,
	instructions text NOT NULL,
	PRIMARY KEY (scenario_id, item)
) ON COMMIT DROP;

INSERT INTO hospital_seed_medications VALUES
	(1, 1, 'Amlodipine', '5 mg tablet', '1 tablet (5 mg)', 'Oral', 'Once daily', 30, 30, 'tablets', 2, 'Take at the same time each day. Continue home blood pressure monitoring.'),
	(2, 1, 'Metformin hydrochloride', '500 mg tablet', '1 tablet (500 mg)', 'Oral', 'Twice daily with meals', 30, 60, 'tablets', 2, 'Take with meals to reduce stomach upset. Requires kidney function monitoring.'),
	(3, 1, 'Paracetamol (acetaminophen)', '500 mg tablet', '2 tablets (1,000 mg)', 'Oral', 'Every 6 hours as needed for pain or fever', 5, 40, 'tablets', 0, 'Do not exceed 4,000 mg in 24 hours. Avoid other paracetamol-containing products.'),
	(4, 1, 'Amoxicillin', '500 mg capsule', '1 capsule (500 mg)', 'Oral', 'Twice daily', 10, 20, 'capsules', 0, 'Complete the full course unless instructed otherwise.'),
	(5, 1, 'Nitrofurantoin monohydrate/macrocrystals', '100 mg capsule', '1 capsule (100 mg)', 'Oral', 'Twice daily with food', 5, 10, 'capsules', 0, 'Complete the full course.'),
	(6, 1, 'Amoxicillin', '500 mg capsule', '2 capsules (1,000 mg)', 'Oral', 'Three times daily', 5, 30, 'capsules', 0, 'Complete the course. Seek urgent care if breathing worsens.'),
	(6, 2, 'Paracetamol (acetaminophen)', '500 mg tablet', '2 tablets (1,000 mg)', 'Oral', 'Every 6 hours as needed for fever', 5, 40, 'tablets', 0, 'Do not exceed 4,000 mg in 24 hours. Avoid other paracetamol-containing products.'),
	(7, 1, 'Sumatriptan', '50 mg tablet', '1 tablet (50 mg)', 'Oral', 'At migraine onset; may repeat once after 2 hours if needed', 30, 9, 'tablets', 0, 'Do not exceed 200 mg in 24 hours.'),
	(8, 1, 'Ibuprofen', '400 mg tablet', '1 tablet (400 mg)', 'Oral', 'Every 8 hours with food as needed', 7, 21, 'tablets', 0, 'Take with food. Stay active as tolerated.'),
	(9, 1, 'Cetirizine hydrochloride', '10 mg tablet', '1 tablet (10 mg)', 'Oral', 'Once daily', 30, 30, 'tablets', 1, 'May cause drowsiness.'),
	(9, 2, 'Fluticasone propionate nasal spray', '50 mcg per spray', '2 sprays in each nostril', 'Intranasal', 'Once daily', 30, 1, 'bottle (120 sprays)', 1, 'Shake well before use.'),
	(10, 1, 'Omeprazole', '20 mg delayed-release capsule', '1 capsule (20 mg)', 'Oral', 'Once daily before breakfast', 28, 28, 'capsules', 0, 'Take 30 to 60 minutes before breakfast.'),
	(11, 1, 'Oral rehydration salts (low-osmolarity)', 'Powder sachet', 'Dissolve 1 sachet in the volume of clean water stated on the package', 'Oral', 'Sip frequently and after each loose stool', 3, 10, 'sachets', 0, 'Seek urgent care for blood in stool, persistent vomiting, or signs of dehydration.'),
	(12, 1, 'Budesonide/formoterol inhaler', '160 mcg/4.5 mcg per inhalation', '1 inhalation', 'Inhalation', 'As needed for symptoms', 30, 1, 'inhaler (120 inhalations)', 1, 'Do not exceed 12 inhalations in 24 hours. Rinse mouth after use.'),
	(13, 1, 'Ferrous sulfate', '325 mg tablet (65 mg elemental iron)', '1 tablet (325 mg)', 'Oral', 'Once daily', 30, 30, 'tablets', 2, 'Separate from antacids, calcium, tea, and coffee by at least 2 hours.'),
	(14, 1, 'Levothyroxine sodium', '50 mcg tablet', '1 tablet (50 mcg)', 'Oral', 'Once daily before breakfast', 30, 30, 'tablets', 2, 'Take on an empty stomach 30 to 60 minutes before breakfast. Recheck TSH in 6 to 8 weeks.'),
	(15, 1, 'Atorvastatin', '20 mg tablet', '1 tablet (20 mg)', 'Oral', 'Once daily', 30, 30, 'tablets', 2, 'Report unexplained muscle pain or weakness.'),
	(16, 1, 'Cephalexin', '500 mg capsule', '1 capsule (500 mg)', 'Oral', 'Every 6 hours', 5, 20, 'capsules', 0, 'Complete the course. Seek care if redness spreads or fever worsens.');

INSERT INTO hospital.patients (medical_record_number, given_name, family_name, date_of_birth, sex, email, address)
SELECT 'HOSP-DEMO-P-' || lpad(n::text, 4, '0'),
	CASE WHEN n % 2 = 0
		THEN (ARRAY['Aisha', 'Fatimah', 'Maryam', 'Noura', 'Sara', 'Huda', 'Layla', 'Reem', 'Lina', 'Hana', 'Emily', 'Olivia', 'Sophia', 'Grace', 'Amelia'])[1 + (n / 2) % 15]
		ELSE (ARRAY['Ahmed', 'Mohammed', 'Omar', 'Khalid', 'Faisal', 'Yousef', 'Ali', 'Hassan', 'Ibrahim', 'Saeed', 'James', 'Daniel', 'Michael', 'David', 'Ethan'])[1 + (n / 2) % 15]
	END,
	(ARRAY['Al-Harbi', 'Al-Qahtani', 'Al-Ghamdi', 'Al-Zahrani', 'Al-Otaibi', 'Al-Shehri', 'Al-Mutairi', 'Al-Dossari', 'Haddad', 'Khoury',
		'Smith', 'Johnson', 'Brown', 'Taylor', 'Wilson', 'Clark', 'Lewis', 'Walker', 'Hall', 'Young'])[1 + (n * 7) % 20],
	DATE '1942-01-01' + (n * 7919 % 23000),
	CASE WHEN n % 2 = 0 THEN 'female' ELSE 'male' END,
	'patient' || n || '@example.invalid', 'Synthetic address ' || n
FROM generate_series(1, 1000) AS source(n);

INSERT INTO hospital.doctors (license_number, given_name, family_name, specialty, email)
SELECT 'HOSP-DEMO-D-' || lpad(n::text, 3, '0'),
	(ARRAY['Abdullah', 'Nora', 'Salman', 'Dana', 'Tariq', 'Rana', 'Majed', 'Hessa', 'Adam', 'Laura'])[1 + n % 10],
	(ARRAY['Al-Rashid', 'Al-Saud', 'Al-Amri', 'Al-Malki', 'Nasser', 'Farouk', 'Bennett', 'Carter', 'Morgan', 'Reed'])[1 + (n * 3) % 10],
	CASE WHEN n <= 25 THEN 'Family Medicine' ELSE 'Internal Medicine' END,
	'doctor' || n || '@example.invalid'
FROM generate_series(1, 50) AS source(n);

-- Map generated IDs rather than assuming empty tables or identity values starting at 1.
CREATE TEMP TABLE hospital_seed_patients ON COMMIT DROP AS
SELECT id, sex, date_of_birth, row_number() OVER (ORDER BY medical_record_number) AS ordinal
FROM hospital.patients WHERE medical_record_number LIKE 'HOSP-DEMO-P-%';
CREATE TEMP TABLE hospital_seed_doctors ON COMMIT DROP AS
SELECT id, specialty, row_number() OVER (PARTITION BY specialty ORDER BY license_number) AS specialty_ordinal,
	count(*) OVER (PARTITION BY specialty) AS specialty_count
FROM hospital.doctors WHERE license_number LIKE 'HOSP-DEMO-D-%';

CREATE TEMP TABLE hospital_seed_plan ON COMMIT DROP AS
WITH base AS (
	SELECT n, p.id AS patient_id, p.ordinal AS patient_ordinal, p.sex, p.date_of_birth,
		(n + 3 * ((n - 1) / 1000)) % 10 AS status_slot
	FROM generate_series(1, 5000) AS source(n)
	JOIN hospital_seed_patients p ON p.ordinal = 1 + (n - 1) % 1000
), visits AS (
	SELECT *,
		CASE WHEN status_slot < 7 THEN 'completed' WHEN status_slot = 7 THEN 'in_progress'
			WHEN status_slot = 8 THEN 'scheduled' ELSE 'cancelled' END AS status,
		CASE WHEN status_slot = 7 THEN now() - interval '30 minutes'
			WHEN status_slot = 8 THEN date_trunc('day', now()) + (1 + n % 30) * interval '1 day' + (8 + n % 9) * interval '1 hour'
			ELSE date_trunc('day', now()) - (1 + n % 365) * interval '1 day' + (8 + n % 9) * interval '1 hour' END AS visit_at
	FROM base
), eligible AS (
	SELECT v.*, s.id AS scenario_id, s.specialty,
		row_number() OVER (PARTITION BY v.n ORDER BY s.id) AS choice,
		count(*) OVER (PARTITION BY v.n) AS choices
	FROM visits v
	JOIN hospital_seed_scenarios s ON (s.sex IS NULL OR s.sex = v.sex)
		AND date_part('year', age(v.visit_at::date, v.date_of_birth)) BETWEEN s.min_age AND s.max_age
)
SELECT e.n, e.patient_id, e.patient_ordinal, e.sex, e.status, e.scenario_id, d.id AS doctor_id,
	e.visit_at AS scheduled_at,
	CASE WHEN e.status IN ('completed', 'in_progress') THEN e.visit_at END AS started_at,
	CASE WHEN e.status = 'completed' THEN e.visit_at + (20 + e.n % 20) * interval '1 minute' END AS ended_at
FROM eligible e
JOIN hospital_seed_doctors d ON d.specialty = e.specialty AND d.specialty_ordinal = 1 + e.n % d.specialty_count
WHERE e.choice = 1 + (e.n::bigint * 7919) % e.choices;

INSERT INTO hospital.encounters (encounter_number, patient_id, doctor_id, status, scheduled_at, started_at, ended_at, notes)
SELECT 'HOSP-DEMO-E-' || lpad(p.n::text, 5, '0'), p.patient_id, p.doctor_id, p.status,
	p.scheduled_at, p.started_at, p.ended_at,
	CASE p.status
		WHEN 'scheduled' THEN 'Scheduled outpatient visit for ' || lower(s.name) || '.'
		WHEN 'cancelled' THEN 'Cancelled before clinical assessment.'
		ELSE 'Outpatient assessment for ' || lower(s.name) || '.'
	END
FROM hospital_seed_plan p JOIN hospital_seed_scenarios s ON s.id = p.scenario_id;

CREATE TEMP TABLE hospital_seed_encounters ON COMMIT DROP AS
SELECT e.id, e.doctor_id, e.status, e.started_at, p.n, p.patient_ordinal, p.sex, p.scenario_id
FROM hospital.encounters e
JOIN hospital_seed_plan p ON e.encounter_number = 'HOSP-DEMO-E-' || lpad(p.n::text, 5, '0');

INSERT INTO hospital.encounter_complaints
	(encounter_id, description, is_chief, onset_at, duration_description, severity_score, recorded_at)
SELECT e.id, CASE WHEN item = 1 THEN s.chief_complaint ELSE s.secondary_complaint END,
	item = 1, e.started_at - s.onset_days * interval '1 day', s.duration_description,
	(s.severity_min + (e.n + item) % (s.severity_max - s.severity_min + 1))::smallint,
	e.started_at + item * interval '2 minutes'
FROM hospital_seed_encounters e
JOIN hospital_seed_scenarios s ON s.id = e.scenario_id
CROSS JOIN generate_series(1, 2) AS items(item)
WHERE e.status IN ('completed', 'in_progress');

INSERT INTO hospital.encounter_diagnoses
	(encounter_id, doctor_id, description, code_system, diagnosis_code, clinical_status, is_primary, notes, diagnosed_at)
SELECT e.id, e.doctor_id, d.description, 'ICD-10-CM', d.diagnosis_code,
	CASE WHEN NOT d.is_primary THEN 'ruled_out' WHEN e.status = 'completed' THEN 'confirmed' ELSE 'provisional' END,
	d.is_primary,
	CASE WHEN d.is_primary AND e.status = 'in_progress' THEN 'Working diagnosis; assessment in progress.' ELSE d.note END,
	e.started_at + interval '15 minutes'
FROM hospital_seed_encounters e
JOIN hospital_seed_diagnoses d ON d.scenario_id = e.scenario_id
WHERE e.status IN ('completed', 'in_progress');

INSERT INTO hospital.prescriptions (encounter_id, doctor_id, status, prescribed_at, notes)
SELECT e.id, e.doctor_id, CASE WHEN e.status = 'completed' THEN 'issued' ELSE 'draft' END,
	e.started_at + interval '20 minutes',
	'Synthetic test prescription for ' || lower(s.name) || '; not for dispensing.'
FROM hospital_seed_encounters e JOIN hospital_seed_scenarios s ON s.id = e.scenario_id
WHERE e.status IN ('completed', 'in_progress');

INSERT INTO hospital.prescription_items
	(prescription_id, medication_name, strength, dose, route, frequency, duration_days,
	 quantity, quantity_unit, refills, starts_on, ends_on, instructions)
SELECT p.id, m.medication_name, m.strength, m.dose, m.route, m.frequency, m.duration_days,
	m.quantity, m.quantity_unit, m.refills, p.prescribed_at::date,
	p.prescribed_at::date + m.duration_days - 1, m.instructions
FROM hospital.prescriptions p
JOIN hospital_seed_encounters e ON e.id = p.encounter_id
JOIN hospital_seed_medications m ON m.scenario_id = e.scenario_id;

INSERT INTO hospital.encounter_vital_signs
	(encounter_id, measured_at, temperature_celsius, systolic_bp_mmhg, diastolic_bp_mmhg,
	 heart_rate_bpm, respiratory_rate_per_minute, oxygen_saturation_percent, weight_kg, height_cm, pain_score, notes)
SELECT e.id, e.started_at + (item - 1) * interval '10 minutes',
	v.temp_min + ((e.n * 7 + item * 3) % (round((v.temp_max - v.temp_min) * 10)::integer + 1)) / 10.0,
	(v.systolic_min + (e.n * 11 + item * 5) % (v.systolic_max - v.systolic_min + 1))::smallint,
	(v.diastolic_min + (e.n * 13 + item * 3) % (v.diastolic_max - v.diastolic_min + 1))::smallint,
	(v.heart_rate_min + (e.n * 17 + item * 7) % (v.heart_rate_max - v.heart_rate_min + 1))::smallint,
	(v.respiratory_rate_min + (e.n * 19 + item) % (v.respiratory_rate_max - v.respiratory_rate_min + 1))::smallint,
	v.spo2_min + (e.n * 23 + item) % (v.spo2_max - v.spo2_min + 1),
	round((v.bmi_min + ((e.patient_ordinal * 13) % (round((v.bmi_max - v.bmi_min) * 10)::integer + 1)) / 10.0)
		* power(h.height_cm / 100.0, 2), 1),
	h.height_cm,
	(v.pain_min + (e.n * 29 + item) % (v.pain_max - v.pain_min + 1))::smallint,
	CASE WHEN item = 1 THEN 'Initial triage measurement.' ELSE 'Repeat measurement after rest.' END
FROM hospital_seed_encounters e
JOIN hospital_seed_vital_profiles v ON v.scenario_id = e.scenario_id
CROSS JOIN LATERAL (SELECT CASE WHEN e.sex = 'female' THEN 152 + (e.patient_ordinal * 7) % 19
	ELSE 165 + (e.patient_ordinal * 7) % 21 END::numeric AS height_cm) h
CROSS JOIN generate_series(1, 2) AS items(item)
WHERE e.status IN ('completed', 'in_progress');

DO $$
DECLARE
	expected_items bigint;
	actual_items bigint;
BEGIN
	SELECT count(*) INTO expected_items
	FROM hospital_seed_encounters e JOIN hospital_seed_medications m ON m.scenario_id = e.scenario_id
	WHERE e.status IN ('completed', 'in_progress');
	SELECT count(*) INTO actual_items
	FROM hospital.prescription_items i JOIN hospital.prescriptions p ON p.id = i.prescription_id
	JOIN hospital_seed_encounters e ON e.id = p.encounter_id;

	IF (SELECT count(*) FROM hospital_seed_patients) <> 1000
		OR (SELECT count(*) FROM hospital_seed_doctors) <> 50
		OR (SELECT count(*) FROM hospital_seed_encounters) <> 5000
		OR (SELECT count(*) FROM hospital_seed_encounters WHERE status = 'completed') <> 3500
		OR (SELECT count(*) FROM hospital_seed_encounters WHERE status = 'in_progress') <> 500
		OR (SELECT count(*) FROM hospital.encounter_complaints c JOIN hospital_seed_encounters e ON e.id = c.encounter_id) <> 8000
		OR (SELECT count(*) FROM hospital.encounter_diagnoses d JOIN hospital_seed_encounters e ON e.id = d.encounter_id) <> 8000
		OR (SELECT count(*) FROM hospital.prescriptions p JOIN hospital_seed_encounters e ON e.id = p.encounter_id) <> 4000
		OR actual_items <> expected_items
		OR (SELECT count(*) FROM hospital.encounter_vital_signs v JOIN hospital_seed_encounters e ON e.id = v.encounter_id) <> 8000 THEN
		RAISE EXCEPTION 'Synthetic seed counts did not match expectations; transaction aborted.';
	END IF;

	IF EXISTS (
		SELECT 1 FROM hospital_seed_plan p
		JOIN hospital_seed_scenarios s ON s.id = p.scenario_id
		JOIN hospital.patients pt ON pt.id = p.patient_id
		JOIN hospital.doctors d ON d.id = p.doctor_id
		WHERE (s.sex IS NOT NULL AND s.sex <> pt.sex)
			OR date_part('year', age(p.scheduled_at::date, pt.date_of_birth)) NOT BETWEEN s.min_age AND s.max_age
			OR d.specialty <> s.specialty)
		OR EXISTS (
		SELECT 1 FROM hospital.encounter_diagnoses dx
		JOIN hospital_seed_encounters e ON e.id = dx.encounter_id
		LEFT JOIN hospital_seed_diagnoses expected ON expected.scenario_id = e.scenario_id
			AND expected.is_primary = dx.is_primary AND expected.diagnosis_code = dx.diagnosis_code
		WHERE expected.scenario_id IS NULL) THEN
		RAISE EXCEPTION 'Synthetic scenario consistency check failed; transaction aborted.';
	END IF;

	RAISE NOTICE 'Seed complete: 1,000 patients, 50 doctors, 5,000 encounters, 8,000 complaints, 8,000 diagnoses, 4,000 prescriptions, % prescription items, 8,000 vital-sign readings.', actual_items;
END;
$$;

COMMIT;
