# Marketing Trend Prediction System – AI Component

This folder contains the completed AI, Machine Learning, data processing, data collection, and FastAPI components of the Marketing Trend Prediction System.

This README documents the implemented AI component and the important decisions that should be preserved when integrating or continuing the project.

---

## AI Pipeline

The implemented pipeline follows this flow:

External Data Sources  
→ Data Collection  
→ RawData  
→ Cleaning & NLP Processing  
→ ProcessedData  
→ Feature Engineering  
→ Trend Analysis  
→ Trend Score  
→ Cross-Source Validation  
→ Machine Learning Prediction  
→ Confidence & SHAP Explainability  
→ Trend / TrendHistory  
→ FastAPI

---

## Data Sources

The currently implemented data sources are:

### Google Trends

Google Trends is collected using the `pytrends` Python library.

No Google Trends API key is required in the current implementation.

Google Trends values represent relative search interest on a 0–100 scale, not absolute search volume.

### News API

News data is collected using News API.

Required environment variable:

```text
NEWS_API_KEY
```

### YouTube

YouTube data is collected using the YouTube API.

Required environment variable:

```text
YOUTUBE_API_KEY
```

YouTube is currently treated as an active Primary source for cross-source validation because Reddit is unavailable in the current implementation.

---

## Database

The AI component uses the existing SQL Server database:

```text
TrendPredictionDB
```

The database script is available in:

```text
Database/TrendPredictionDB.sql
```

The Python database connection is configured in:

```text
database/db_connection.py
```

The current development configuration uses:

- SQL Server
- localhost
- Windows Authentication
- TrustServerCertificate

The AI component uses the existing project tables and does not require a separate AI database.

---

## Project Structure

```text
analysis/
```

Contains trend analysis and Trend Score logic.

```text
collectors/
```

Contains Google Trends, News API, and YouTube data collectors.

```text
database/
```

Contains SQL Server repository and database access functions.

```text
processing/
```

Contains cleaning, NLP, keyword extraction, sentiment analysis, semantic relevance analysis, feature engineering, and keyword processing.

```text
ml/
```

Contains dataset building, model training, prediction, and SHAP explainability.

```text
models/
```

Contains the trained model used by the deployed prediction system.

```text
pipeline/
```

Contains the automated operational pipeline.

```text
api/
```

Contains the FastAPI service.

```text
generative_ai/
```

Contains the optional Gemini natural-language explanation feature.

---

## Python Dependencies

All required Python packages are listed in:

```text
requirements.txt
```

Create a virtual environment:

```powershell
python -m venv .venv
```

Install the project dependencies:

```powershell
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
```

The `.venv` folder is intentionally excluded from GitHub.

---

## Environment Variables and API Keys

API keys are stored locally in:

```text
.env
```

The `.env` file is intentionally excluded from GitHub using `.gitignore`.

The current environment variables are:

```text
NEWS_API_KEY=
YOUTUBE_API_KEY=
GEMINI_API_KEY=
```

Google Trends does not require a key because the current implementation uses the `pytrends` library.

API key values must be shared privately with authorized team members.

Do not commit `.env` or API keys to GitHub.

---

## NLP and Processing

The processing layer includes:

- Text cleaning
- NLP processing using spaCy
- Keyword extraction
- Sentiment analysis
- Semantic relevance analysis using Sentence Transformers

The semantic relevance component uses:

```text
all-MiniLM-L6-v2
```

Processed results are stored in the project database for later analysis and prediction.

---

## Feature Engineering

The Machine Learning pipeline uses seven features:

1. Volume
2. Growth
3. Velocity
4. Engagement
5. Sentiment
6. Relevance
7. Historical Behavior

These features are calculated from the collected and processed project data.

Feature values are not manually generated for the deployed system.

---

## Trend Analysis

The analysis layer calculates the current trend information and Trend Score.

Trend Score is separate from the Machine Learning prediction.

The system also performs cross-source validation using currently active Primary data sources.

A trend can therefore have:

- Trend Score
- Validation Status
- ML Prediction
- Prediction Confidence

These values represent different parts of the analysis and should not be treated as the same metric.

---

## Machine Learning Models

Two Machine Learning models were evaluated:

- Random Forest
- XGBoost

Random Forest was selected as the best-performing model among the evaluated models based on temporal validation Macro F1.

The selected trained model is saved in:

```text
models/best_trend_model.joblib
```

### Important

The saved model is the prediction engine used by the current system.

Normal system operation does **not** require retraining the model.

A newly added user-defined keyword can use the existing trained model after its data has passed through the operational pipeline.

Do not retrain the model every time a user adds a new keyword.

---

## Prediction Output

The prediction system produces:

- Prediction
- Confidence
- Seven feature values
- SHAP explanation

Prediction classes are:

```text
Increasing
Stable
Decreasing
```

SHAP explains which features influenced the model's prediction.

SHAP does not replace the prediction and is not stored in a separate database table in the current implementation.

---

## User-Defined Keywords

The system supports predefined and user-defined keywords.

When a new user-defined keyword is created, the operational pipeline can automatically:

1. Collect available source data
2. Store RawData
3. Process the collected data
4. Calculate features
5. Perform trend analysis
6. Calculate Trend Score
7. Perform cross-source validation
8. Generate an ML prediction
9. Calculate prediction confidence
10. Save TrendHistory

The pipeline uses the existing saved model for prediction.

---

## FastAPI

FastAPI exposes the completed AI functionality for integration with the rest of the system.

Run the service from the `AI` folder:

```powershell
.\.venv\Scripts\python.exe -m uvicorn api.main:app --reload
```

API documentation:

```text
http://127.0.0.1:8000/docs
```

### Available Endpoints

```text
GET /health
```

Checks whether the FastAPI service is running.

```text
GET /categories
```

Returns the system categories.

```text
GET /trends
```

Returns stored trend analysis results by category and optionally by keyword.

```text
GET /predict
```

Returns the ML prediction, confidence, current features, and SHAP explanation for a keyword.

```text
POST /keywords
```

Handles user-defined keywords and executes the operational pipeline for newly created keywords.

```text
POST /chat
```

Provides the optional Generative AI explanation feature.

---

## Generative AI – Important Design Decision

Gemini is an **additional explanation feature**.

It is NOT the system's prediction model.

The trained Machine Learning model remains responsible for:

- Trend prediction
- Prediction confidence

The dashboard and core trend functionality should therefore rely on the actual system results, including:

- Trend data
- Trend Score
- Prediction
- Confidence
- Features
- SHAP explanation

They should **not depend on Gemini to produce the prediction or core dashboard values**.

Gemini receives existing system results and converts them into a natural-language explanation for the user.

It must not:

- Replace the trained ML model
- Change the prediction
- Recalculate the prediction
- Invent trend statistics
- Become a required dependency for the core dashboard

If Gemini is temporarily unavailable, the main trend prediction system should continue operating normally.

Only the optional natural-language explanation feature may be unavailable.

---

## Important Decisions to Preserve

- The trained ML model is the core prediction engine.
- Gemini is optional and explanatory only.
- The dashboard should not depend on Gemini for core trend results.
- Google Trends currently uses `pytrends`, not an API key.
- News API and YouTube require API keys.
- API keys must remain outside GitHub.
- `requirements.txt` contains the Python environment dependencies.
- `best_trend_model.joblib` is the deployed trained model.
- A new user-defined keyword does not automatically require model retraining.
- SHAP is calculated in Python and does not require a separate SHAP database table.
- Trend Score and ML Prediction are separate outputs.
- Cross-source validation and ML prediction are separate processes.
- The operational pipeline is designed to work across active keywords and categories, not only the keywords used during testing.

---

## Current Status

The AI component currently includes:

- SQL Server integration
- Google Trends collection
- News API collection
- YouTube collection
- Raw data storage
- Data cleaning
- NLP processing
- Keyword extraction
- Sentiment analysis
- Semantic relevance
- Feature engineering
- Trend analysis
- Trend Score
- Cross-source validation
- Random Forest and XGBoost evaluation
- Saved trained model
- Prediction and confidence
- SHAP explainability
- Trend History
- User-defined keyword pipeline
- FastAPI endpoints
- Optional Gemini explanation feature

The AI component is ready for integration with the remaining project components.
