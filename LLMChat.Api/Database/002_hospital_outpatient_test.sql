BEGIN;

-- Synthetic records only; the transaction rolls back all test data.
DO $$
DECLARE
	patient bigint;
	doctor bigint;
	encounter bigint;
	prescription bigint;
	test record;
	actual_state text;
BEGIN
	INSERT INTO hospital.patients (medical_record_number, given_name, family_name, date_of_birth, sex)
	VALUES ('TEST-' || gen_random_uuid(), 'Synthetic', 'Patient', DATE '2000-01-01', 'unknown')
	RETURNING id INTO patient;
	INSERT INTO hospital.doctors (license_number, given_name, family_name, specialty)
	VALUES ('TEST-' || gen_random_uuid(), 'Synthetic', 'Doctor', 'Test specialty')
	RETURNING id INTO doctor;
	INSERT INTO hospital.encounters (encounter_number, patient_id, doctor_id, status, started_at)
	VALUES ('TEST-' || gen_random_uuid(), patient, doctor, 'in_progress', now())
	RETURNING id INTO encounter;
	INSERT INTO hospital.encounter_complaints (encounter_id, description, is_chief)
	VALUES (encounter, 'Synthetic complaint', true), (encounter, 'Secondary synthetic complaint', false);
	INSERT INTO hospital.encounter_diagnoses (encounter_id, doctor_id, description, is_primary)
	VALUES (encounter, doctor, 'Synthetic diagnosis, not medical advice', true);
	INSERT INTO hospital.prescriptions (encounter_id, doctor_id)
	VALUES (encounter, doctor) RETURNING id INTO prescription;
	INSERT INTO hospital.prescription_items (prescription_id, medication_name, strength, dose, route, frequency)
	VALUES (prescription, 'Synthetic medication A', 'Test strength', 'Test dose', 'Test route', 'Test frequency'),
		   (prescription, 'Synthetic medication B', 'Test strength', 'Test dose', 'Test route', 'Test frequency');
	INSERT INTO hospital.encounter_vital_signs (encounter_id, pain_score)
	VALUES (encounter, 0), (encounter, 10);

	FOR test IN SELECT * FROM (VALUES
		('23505', format('INSERT INTO hospital.encounter_complaints (encounter_id, description, is_chief) VALUES (%s, ''Duplicate chief'', true)', encounter)),
		('23505', format('INSERT INTO hospital.encounter_diagnoses (encounter_id, doctor_id, description, is_primary) VALUES (%s, %s, ''Duplicate primary'', true)', encounter, doctor)),
		('23503', format('DELETE FROM hospital.patients WHERE id = %s', patient)),
		('23503', format('INSERT INTO hospital.encounters (encounter_number, patient_id, doctor_id) VALUES (''TEST-INVALID-FK'', -1, %s)', doctor)),
		('23514', format('UPDATE hospital.encounters SET status = ''completed'' WHERE id = %s', encounter)),
		('23514', format('UPDATE hospital.encounters SET ended_at = started_at - interval ''1 second'' WHERE id = %s', encounter)),
		('23514', format('INSERT INTO hospital.encounter_diagnoses (encounter_id, doctor_id, description, diagnosis_code) VALUES (%s, %s, ''Test'', ''Unpaired code'')', encounter, doctor)),
		('23514', format('INSERT INTO hospital.encounter_vital_signs (encounter_id) VALUES (%s)', encounter)),
		('23514', format('INSERT INTO hospital.encounter_vital_signs (encounter_id, systolic_bp_mmhg) VALUES (%s, 120)', encounter)),
		('23514', format('INSERT INTO hospital.encounter_vital_signs (encounter_id, oxygen_saturation_percent) VALUES (%s, 101)', encounter)),
		('23514', format('INSERT INTO hospital.encounter_vital_signs (encounter_id, pain_score) VALUES (%s, -1)', encounter)),
		('23514', format('INSERT INTO hospital.encounter_vital_signs (encounter_id, weight_kg) VALUES (%s, ''NaN'')', encounter)),
		('23514', format('UPDATE hospital.prescription_items SET quantity = -1, quantity_unit = ''test'' WHERE prescription_id = %s', prescription)),
		('23514', format('UPDATE hospital.prescription_items SET quantity = 1 WHERE prescription_id = %s', prescription)),
		('23514', format('UPDATE hospital.prescription_items SET ends_on = DATE ''2000-01-01'' WHERE prescription_id = %s', prescription))
	) AS tests(expected_state, statement)
	LOOP
		actual_state := NULL;
		BEGIN
			EXECUTE test.statement;
		EXCEPTION WHEN integrity_constraint_violation THEN
			GET STACKED DIAGNOSTICS actual_state = RETURNED_SQLSTATE;
		END;
		IF actual_state IS DISTINCT FROM test.expected_state THEN
			RAISE EXCEPTION 'Expected SQLSTATE %, got % for %', test.expected_state, actual_state, test.statement;
		END IF;
	END LOOP;

	UPDATE hospital.encounters SET status = 'completed', ended_at = now() WHERE id = encounter;
	RAISE NOTICE 'Hospital schema tests passed: linked records, multiple items/readings, and 15 invalid-input checks.';
END;
$$;

ROLLBACK;
