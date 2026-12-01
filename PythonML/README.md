# PythonML claim rejection model

This project trains a binary classifier to estimate the probability that a
claim will be rejected. It expects `datasets/training_claims.csv`, including
the columns used in `main.py` and a binary `rejected` target.

## Install dependencies

From the repository root, install the Python packages:

```powershell
python -m pip install -r .\PythonML\requirements.txt
```

## Train and evaluate

Run from the repository root:

```powershell
python .\PythonML\main.py
```

The script prints ROC-AUC and Brier score on the held-out test split, followed
by an example claim risk summary. It saves the calibrated model, feature
columns, training median, and aggregated historical rates to
`PythonML/claim_model.joblib`. Running training again replaces this file.

The training-set median is used to calculate the high-value feature in all
splits and when predicting; validation and test claims no longer use their own
batch medians.

## Predict a new claim

Edit a copy of `example_claim.json` with the new claim's details, then run:

```powershell
python .\PythonML\main.py predict .\PythonML\example_claim.json
```

From inside `PythonML`, use `python main.py` to train and
`python main.py predict example_claim.json` to predict. Prediction loads the
saved model without retraining; train first. An alternate model location can
be supplied with `--model PATH` for either command.

All fields in the example are required. Dates must be parseable, categorical
values and procedure codes must be strings, numeric values must be non-negative,
and `missing_document` and `authorization_required` must be 0 or 1.
Separate multiple procedure codes with `|`; an empty string represents no
procedure codes. Unseen categories use the training global rejection rate for
historical features.

The payment, payment-time and appeal-success figures are placeholders, not
trained predictions. Test metrics do not establish production readiness.
The saved artifact contains training-derived aggregate rates and must be
handled accordingly. Only load trusted model files: joblib files can execute
code when loaded. Use the same Python and package versions for training and
prediction; retrain if the environment changes.
