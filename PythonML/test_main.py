import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import pandas as pd


PROJECT_DIR = Path(__file__).resolve().parent
SCRIPT = PROJECT_DIR / "main.py"


class SavedModelTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp_dir = tempfile.TemporaryDirectory()
        cls.temp_path = Path(cls.temp_dir.name)
        cls.model = cls.temp_path / "model.joblib"
        result = subprocess.run(
            [sys.executable, str(SCRIPT), "train", "--model", str(cls.model)],
            capture_output=True, text=True, check=True,
        )
        sample = result.stdout.split("Sample Claim Intelligence:\n", 1)[1]
        cls.training_sample = json.loads(sample.split("\n\nSaved model:", 1)[0])

        dataset = pd.read_csv(PROJECT_DIR / "datasets" / "training_claims.csv")
        dataset = dataset.sort_values("submission_date").reset_index(drop=True)
        first_test = dataset.iloc[[int(len(dataset) * 0.85)]]
        cls.claim = json.loads(first_test.to_json(orient="records"))[0]

    @classmethod
    def tearDownClass(cls):
        cls.temp_dir.cleanup()

    def run_prediction(self, claim):
        claim_path = self.temp_path / "claim.json"
        claim_path.write_text(json.dumps(claim), encoding="utf-8")
        return subprocess.run(
            [sys.executable, str(SCRIPT), "predict", str(claim_path), "--model", str(self.model)],
            capture_output=True, text=True,
        )

    def test_saved_model_matches_test_prediction(self):
        result = self.run_prediction(self.claim)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(result.stdout), self.training_sample)

    def test_unseen_categories_and_empty_procedures(self):
        claim = dict(self.claim, payer="New payer", provider_specialty="New specialty",
                     primary_diagnosis_code="NEW", procedure_codes="")
        result = self.run_prediction(claim)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(result.stdout)["claim_id"], claim["claim_id"])

    def test_missing_field_is_reported(self):
        claim = dict(self.claim)
        del claim["payer"]
        result = self.run_prediction(claim)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Missing required claim fields: payer", result.stderr)


if __name__ == "__main__":
    unittest.main()
