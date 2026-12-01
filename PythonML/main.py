import argparse
import json
import math
from pathlib import Path

import joblib
import numpy as np
import pandas as pd
from sklearn.calibration import CalibratedClassifierCV
from sklearn.compose import ColumnTransformer
from sklearn.ensemble import HistGradientBoostingClassifier
from sklearn.frozen import FrozenEstimator
from sklearn.metrics import brier_score_loss, roc_auc_score
from sklearn.model_selection import KFold
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import OneHotEncoder, StandardScaler


PROJECT_DIR = Path(__file__).resolve().parent
DEFAULT_MODEL_PATH = PROJECT_DIR / "claim_model.joblib"


def build_features(df: pd.DataFrame, median_amount: float) -> pd.DataFrame:
    """Create calendar, pipe-delimited code, and domain interaction features."""
    out = df.copy()

    dt = pd.to_datetime(out["submission_date"])
    out["sub_month"] = dt.dt.month
    out["sub_dayofweek"] = dt.dt.day_of_week
    out["sub_is_month_end"] = dt.dt.is_month_end.astype(int)

    proc_lists = (
        out["procedure_codes"]
        .fillna("")
        .str.split("|")
        .apply(lambda codes: [c.strip() for c in codes if c.strip()])
    )
    out["parsed_proc_count"] = proc_lists.apply(len)
    out["unique_proc_count"] = proc_lists.apply(lambda codes: len(set(codes)))
    out["proc_repeat_ratio"] = np.where(
        out["parsed_proc_count"] > 0,
        1.0 - (out["unique_proc_count"] / out["parsed_proc_count"]),
        0.0,
    )

    diag_count = out["diagnosis_count"].clip(lower=1)
    line_count = out["service_line_count"].clip(lower=1)
    out["lines_per_diag"] = out["service_line_count"] / diag_count
    out["amount_per_line"] = out["total_claim_amount"] / line_count

    out["high_value_missing_doc"] = (
        (out["missing_document"] == 1) & (out["total_claim_amount"] >= median_amount)
    ).astype(int)
    out["auth_and_prev_rej"] = (
        (out["authorization_required"] == 1) & (out["previous_rejections"] > 0)
    ).astype(int)

    # Indicator flags for common CPT/procedure codes in the dataset
    common_procs = [
        "80053", "72148", "81001", "36415", "73562",
        "99214", "71250", "93000", "94640", "93306", "99213",
    ]
    for code in common_procs:
        out[f"has_proc_{code}"] = proc_lists.apply(lambda codes, target=code: int(target in codes))

    return out


def fit_historical_rates(train_df: pd.DataFrame) -> dict:
    """Fit smoothed historical rejection rates using only training labels."""
    global_rate = float(train_df["rejected"].mean())
    smoothing_weight = 10.0
    rate_maps = {}

    for col, out_col in [
        ("payer", "hist_payer_rej_rate"),
        ("provider_specialty", "hist_specialty_rej_rate"),
        ("primary_diagnosis_code", "hist_diag_rej_rate"),
    ]:
        stats = train_df.groupby(col)["rejected"].agg(["count", "mean"])
        smoothed = (stats["count"] * stats["mean"] + smoothing_weight * global_rate) / (
            stats["count"] + smoothing_weight
        )
        rate_maps[out_col] = smoothed.to_dict()

    # Procedure-level historical rejection rate averaged across procedures in each claim
    proc_records = []
    for _, row in train_df.iterrows():
        for code in {c.strip() for c in str(row["procedure_codes"]).split("|") if c.strip()}:
            proc_records.append((code, row["rejected"]))

    if proc_records:
        proc_df = pd.DataFrame(proc_records, columns=["proc", "rejected"])
        p_stats = proc_df.groupby("proc")["rejected"].agg(["count", "mean"])
        p_smoothed = (p_stats["count"] * p_stats["mean"] + smoothing_weight * global_rate) / (
            p_stats["count"] + smoothing_weight
        )
        p_map = p_smoothed.to_dict()
    else:
        p_map = {}

    rate_maps["hist_avg_proc_rej_rate"] = p_map
    return {"global_rate": global_rate, "rate_maps": rate_maps}


def apply_historical_rates(target_df: pd.DataFrame, historical_rates: dict) -> pd.DataFrame:
    """Apply previously fitted rates, falling back to the training global rate."""
    res = pd.DataFrame(index=target_df.index)
    global_rate = historical_rates["global_rate"]
    rate_maps = historical_rates["rate_maps"]
    for col, out_col in [
        ("payer", "hist_payer_rej_rate"),
        ("provider_specialty", "hist_specialty_rej_rate"),
        ("primary_diagnosis_code", "hist_diag_rej_rate"),
    ]:
        res[out_col] = target_df[col].map(rate_maps[out_col]).fillna(global_rate)

    p_map = rate_maps["hist_avg_proc_rej_rate"]

    def avg_proc_rate(codes_str: str) -> float:
        codes = [c.strip() for c in str(codes_str).split("|") if c.strip()]
        if not codes:
            return global_rate
        return float(np.mean([p_map.get(c, global_rate) for c in codes]))

    res["hist_avg_proc_rej_rate"] = target_df["procedure_codes"].apply(avg_proc_rate)
    return res


def format_claim_intelligence(row_raw: pd.Series, row_feat: pd.Series, prob: float) -> dict:
    """Build the Claim Intelligence payload for a single claim."""
    risk_level = "High" if prob >= 0.65 else ("Medium" if prob >= 0.35 else "Low")

    risk_factors = []
    if row_feat["hist_payer_rej_rate"] >= 0.32:
        risk_factors.append("Similar claims have historically been rejected by this payer.")
    if row_feat["hist_avg_proc_rej_rate"] >= 0.32:
        risk_factors.append("The procedure has a higher-than-average denial rate.")
    if int(row_raw["missing_document"]) == 1:
        risk_factors.append("Supporting documentation may be insufficient.")
    if int(row_raw["previous_rejections"]) > 0:
        risk_factors.append("The claim has prior rejection history.")
    if not risk_factors:
        risk_factors.append("No major historical or documentation risk flags detected.")

    if risk_level == "High" or int(row_raw["missing_document"]) == 1:
        recommended_action = "Send the claim for manual review before submission."
    elif risk_level == "Medium":
        recommended_action = "Verify coding, authorization, and attachments before submission."
    else:
        recommended_action = "Proceed with standard submission workflow."

    # Placeholder heuristic estimates until settlement/appeal columns are available
    expected_payment = round(float(row_raw["total_claim_amount"]) * (1.0 - prob) * 0.95, 2)
    expected_payment_days = int(round(20 + prob * 25 + int(row_raw["authorization_required"]) * 5))
    appeal_success_prob = int(round(np.clip(0.85 - prob * 0.35, 0.25, 0.90) * 100))

    return {
        "claim_id": row_raw["claim_id"],
        "risk_level": risk_level,
        "rejection_probability": f"{int(round(prob * 100))}%",
        "expected_payment": f"{expected_payment:,.2f} SAR",
        "expected_payment_time": f"{expected_payment_days} days",
        "appeal_success_probability": f"{appeal_success_prob}%",
        "potential_risk_factors": risk_factors,
        "recommended_action": recommended_action,
    }


def train(model_path: Path):
    dataset_path = PROJECT_DIR / "datasets" / "training_claims.csv"
    df = pd.read_csv(dataset_path).sort_values("submission_date").reset_index(drop=True)

    # Chronological split: 70% train, 15% calibration/validation, 15% test
    n = len(df)
    train_end = int(n * 0.70)
    val_end = int(n * 0.85)

    raw_train = df.iloc[:train_end].reset_index(drop=True)
    raw_val = df.iloc[train_end:val_end].reset_index(drop=True)
    raw_test = df.iloc[val_end:].reset_index(drop=True)

    median_amount = float(raw_train["total_claim_amount"].median())
    feat_train = build_features(raw_train, median_amount)
    feat_val = build_features(raw_val, median_amount)
    feat_test = build_features(raw_test, median_amount)

    # Out-of-fold historical rates inside train to prevent target leakage
    rate_cols = [
        "hist_payer_rej_rate",
        "hist_specialty_rej_rate",
        "hist_diag_rej_rate",
        "hist_avg_proc_rej_rate",
    ]
    oof_rates = pd.DataFrame(index=raw_train.index, columns=rate_cols, dtype=float)
    kf = KFold(n_splits=5, shuffle=True, random_state=42)

    for tr_idx, va_idx in kf.split(raw_train):
        oof_rates.iloc[va_idx] = apply_historical_rates(
            raw_train.iloc[va_idx], fit_historical_rates(raw_train.iloc[tr_idx])
        )

    historical_rates = fit_historical_rates(raw_train)
    feat_train = pd.concat([feat_train, oof_rates], axis=1)
    feat_val = pd.concat([feat_val, apply_historical_rates(raw_val, historical_rates)], axis=1)
    feat_test = pd.concat([feat_test, apply_historical_rates(raw_test, historical_rates)], axis=1)

    cat_cols = ["payer", "provider_specialty", "primary_diagnosis_code"]
    proc_flags = [c for c in feat_train.columns if c.startswith("has_proc_")]
    num_cols = [
        "patient_age",
        "previous_rejections",
        "missing_document",
        "authorization_required",
        "total_claim_amount",
        "diagnosis_count",
        "service_line_count",
        "sub_month",
        "sub_dayofweek",
        "sub_is_month_end",
        "parsed_proc_count",
        "unique_proc_count",
        "proc_repeat_ratio",
        "lines_per_diag",
        "amount_per_line",
        "high_value_missing_doc",
        "auth_and_prev_rej",
        *rate_cols,
        *proc_flags,
    ]
    feature_cols = cat_cols + num_cols

    preprocessor = ColumnTransformer(
        transformers=[
            ("num", StandardScaler(), num_cols),
            ("cat", OneHotEncoder(handle_unknown="ignore", sparse_output=False), cat_cols),
        ]
    )

    # Swap HistGradientBoostingClassifier in when you have more rows/stronger non-linear signal
    base_estimator = Pipeline(
        steps=[
            ("prep", preprocessor),
            ("clf", HistGradientBoostingClassifier(max_depth=4, learning_rate=0.05, max_iter=150, random_state=42)),
        ]
    )

    base_estimator.fit(feat_train[feature_cols], raw_train["rejected"])

    calibrated_model = CalibratedClassifierCV(
        estimator=FrozenEstimator(base_estimator),
        method="sigmoid",
    )
    calibrated_model.fit(feat_val[feature_cols], raw_val["rejected"])

    test_probs = calibrated_model.predict_proba(feat_test[feature_cols])[:, 1]
    print(f"Test ROC-AUC:     {roc_auc_score(raw_test['rejected'], test_probs):.4f}")
    print(f"Test Brier Score: {brier_score_loss(raw_test['rejected'], test_probs):.4f}")

    sample_card = format_claim_intelligence(
        raw_test.iloc[0], feat_test.iloc[0], float(test_probs[0])
    )
    print("\nSample Claim Intelligence:")
    print(json.dumps(sample_card, indent=2))
    joblib.dump(
        {
            "model": calibrated_model,
            "feature_cols": feature_cols,
            "median_amount": median_amount,
            "historical_rates": historical_rates,
        },
        model_path,
    )
    print(f"\nSaved model: {model_path}")


def predict(claim_path: Path, model_path: Path):
    with claim_path.open(encoding="utf-8") as claim_file:
        claim = json.load(claim_file)
    if not isinstance(claim, dict):
        raise ValueError("The claim JSON must be an object.")

    string_fields = [
        "claim_id", "payer", "provider_specialty", "submission_date",
        "primary_diagnosis_code", "procedure_codes",
    ]
    numeric_fields = [
        "patient_age", "previous_rejections", "missing_document",
        "authorization_required", "total_claim_amount", "diagnosis_count",
        "service_line_count",
    ]
    missing = [field for field in string_fields + numeric_fields if field not in claim]
    if missing:
        raise ValueError(f"Missing required claim fields: {', '.join(missing)}")
    for field in string_fields:
        if not isinstance(claim[field], str) or (field != "procedure_codes" and not claim[field].strip()):
            raise ValueError(f"{field} must be a non-empty string." if field != "procedure_codes"
                             else "procedure_codes must be a string.")
    for field in numeric_fields:
        value = claim[field]
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value) or value < 0:
            raise ValueError(f"{field} must be a non-negative finite number.")
    for field in ["missing_document", "authorization_required"]:
        if claim[field] not in (0, 1):
            raise ValueError(f"{field} must be 0 or 1.")
    pd.to_datetime(claim["submission_date"], errors="raise")

    saved = joblib.load(model_path)
    raw_claim = pd.DataFrame([claim])
    features = build_features(raw_claim, saved["median_amount"])
    features = pd.concat([features, apply_historical_rates(raw_claim, saved["historical_rates"])], axis=1)
    probability = float(saved["model"].predict_proba(features[saved["feature_cols"]])[0, 1])
    print(json.dumps(format_claim_intelligence(raw_claim.iloc[0], features.iloc[0], probability), indent=2))


def main():
    parser = argparse.ArgumentParser(description="Train a claim rejection model or predict a claim.")
    parser.add_argument("command", nargs="?", choices=["train", "predict"], default="train")
    parser.add_argument("claim", nargs="?", type=Path, help="JSON file containing one claim (for predict)")
    parser.add_argument("--model", type=Path, default=DEFAULT_MODEL_PATH, help="Path to the saved model")
    args = parser.parse_args()
    if args.command == "predict":
        if args.claim is None:
            parser.error("predict requires a claim JSON file")
        predict(args.claim, args.model)
    else:
        if args.claim is not None:
            parser.error("train does not accept a claim JSON file")
        train(args.model)


if __name__ == "__main__":
    main()