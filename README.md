# Bawader
### Intelligent Marketing Trend Prediction System

**From scattered digital signals to explainable market intelligence.**

Bawader is an AI-powered web platform designed to help users discover emerging market trends, investigate products and topics, and understand how public interest may evolve. By bringing together signals from **Google Trends, News API, and YouTube**, Bawader transforms search-interest data, news content, and video engagement into structured analytical insights.

Rather than stopping at trend monitoring, Bawader combines **automatic trend discovery, user-initiated analysis, machine-learning predictions, sentiment analysis, and explainable AI** in one integrated experience. Its goal is to help users move from reacting to yesterday's market activity toward making better-informed decisions about what may be gaining momentum.

> **The idea behind Bawader:** a trend is more than a spike in attention. Understanding its growth, context, relevance, and public response can make that signal far more useful.

---

## At a glance

| | |
|---|---|
| **Project** | Bawader – Marketing Trend Prediction System |
| **Type** | AI-powered web application |
| **Core domains** | Marketing analytics, NLP, machine learning, predictive analytics |
| **Data sources** | Google Trends, News API, YouTube Data API |
| **Prediction horizon** | Seven-day trend-direction estimate |
| **Operational ML model** | Random Forest |
| **Architecture** | Python AI services + FastAPI + ASP.NET Core MVC + SQL Server |
| **Database** | Microsoft SQL Server (`TrendPredictionDB`) |
| **Project context** | B.Sc. Computer Science graduation project, Qassim University |

## Why Bawader?

Digital markets change quickly. A product can attract growing attention across search engines, news coverage, and video platforms before that interest becomes obvious to businesses and consumers. Yet these signals are fragmented, often unstructured, and difficult to interpret together.

Many monitoring workflows focus on what is already happening. Bawader was built to bring several analytical steps into one workflow:

- Collect signals from multiple public digital sources.
- Process and organize raw information using NLP.
- Measure trend strength through multiple analytical indicators.
- Estimate whether a trend may increase, decrease, or remain stable.
- Explain the factors that contribute to a prediction.
- Present findings through interactive visualizations and exportable reports.

Bawader is designed as a **decision-support tool**: it provides evidence and analytical estimates that users can consider alongside their own market knowledge.

---

## What makes Bawader stand out?

### 1. Two ways to explore trends

**Automatic Trend Discovery**

Bawader can search for potential emerging products and topics without requiring users to submit a keyword first. Candidate trends are evaluated against multi-source evidence requirements before proceeding through the analytical workflow.

**User-Initiated Trend Analysis**

Users can submit a product, keyword, or topic they want to investigate. The system validates the input, processes relevant information, and presents an analysis with historical context and a predicted direction.

### 2. Multi-source market signals

Bawader integrates three complementary sources:

| Data source | Signal used in the analysis |
|---|---|
| **Google Trends** | Search-interest measurements and historical interest behavior |
| **News API** | News content and textual context around a topic |
| **YouTube Data API** | Video-related content and audience engagement indicators |

Combining these sources provides a broader analytical view than relying on a single signal. The available data and coverage still depend on each provider's API access, returned records, and historical availability.

### 3. Multi-factor Trend Score

Bawader calculates a **Trend Score** to summarize current trend strength. Its analytical features include:

- **Volume:** the amount of observed activity.
- **Growth:** how interest changes over the analysis period.
- **Velocity:** the rate at which interest changes.
- **Engagement:** audience interaction with relevant content.
- **Sentiment:** polarity derived from collected text.
- **Relevance:** semantic similarity between collected information and the analyzed topic.
- **Historical behavior:** patterns observed in previous interest measurements.

The implemented Trend Score is a **weighted analytical measure** based on these seven indicators:

| Feature | Weight |
|---|---:|
| Growth | 0.25 |
| Volume | 0.20 |
| Velocity | 0.15 |
| Engagement | 0.10 |
| Sentiment | 0.10 |
| Relevance | 0.10 |
| Historical Behavior | 0.10 |

The Trend Score and the machine-learning prediction serve different purposes: **Trend Score describes current analytical strength, while the prediction estimates future direction.** They should not be interpreted as the same metric.

### 4. Predictions users can investigate

The machine-learning component estimates one of three future trend directions:

- **Increasing**
- **Decreasing**
- **Stable**

The prediction uses a 14-day historical input window to estimate trend direction over the following seven days. The result is accompanied by confidence information and historical context to support interpretation.

### 5. Explainable AI with SHAP

A prediction is more useful when users can investigate why it was produced. Bawader integrates **SHAP (SHapley Additive exPlanations)** to show the contribution of influential features to an individual prediction.

The *Understanding This Prediction* experience translates analytical output into a more accessible explanation and helps distinguish historical observations from future estimates.

### 6. People's Pulse: public sentiment at a glance

The **People's Pulse** feature summarizes sentiment expressed in collected news and video-related content. It adds another layer of context to trend analysis by helping users understand the tone of the available public discussion.

### 7. A complete exploration experience

Bawader brings analytical capabilities together with practical application features:

- Interactive trend exploration and historical visualizations.
- Intelligent keyword validation and automatic category classification.
- Personalized user preferences.
- Contextual AI Assistant for questions about a selected trend.
- Trend bookmarking for later reference.
- In-app notifications related to relevant updates and trend changes.
- Individual trend analysis reports.
- Daily, weekly, monthly, and yearly reporting periods.
- PDF reports and CSV exports.
- Administrative functionality for system and data-source management.

---

## How it works

The platform follows an end-to-end analytical workflow:

```mermaid
flowchart TD
    A["External Data Sources"] --> B["Data Collection"]
    B --> C["Cleaning and Preprocessing"]
    C --> D["NLP, Sentiment and Relevance Analysis"]
    D --> E["Feature Engineering"]
    E --> F["Trend Score and Historical Analysis"]
    E --> G["Random Forest Prediction"]
    G --> H["SHAP Explainability"]
    F --> I["Integrated Trend Insights"]
    H --> I
    I --> J["Web Dashboard, Reports and Notifications"]
```

1. **Collect:** retrieve available information from Google Trends, News API, and YouTube.
2. **Prepare:** clean records, handle duplicates, and prepare textual and numerical information.
3. **Understand:** extract and process text, estimate sentiment, and assess semantic relevance.
4. **Engineer features:** derive indicators that represent trend behavior.
5. **Analyze and predict:** calculate trend strength and estimate future direction.
6. **Explain:** use SHAP to identify influential features behind a prediction.
7. **Deliver:** present the results through the web application, visualizations, notifications, and reports.

The platform also runs background processes to refresh existing trends and perform automatic discovery on a **24-hour schedule**.

---

## Machine Learning and Evaluation

Model selection was treated as an evaluation task rather than an assumption. Two algorithms—**Random Forest and XGBoost**—were compared using chronological validation to better respect the time-based nature of trend data and reduce temporal data leakage.

The documented prediction setup uses a 14-day historical window and a seven-day future window. Future Google Trends behavior is used to derive the three target classes.

### Model comparison

| Model | Mean temporal-validation Macro F1 |
|---|---:|
| Random Forest | **0.4305** |
| XGBoost | 0.4180 |

Random Forest achieved the higher mean validation Macro F1 and was selected as the operational model.

### Random Forest temporal test-set results

| Metric | Result |
|---|---:|
| Accuracy | **51.68%** |
| Macro Precision | 46.31% |
| Macro Recall | 49.43% |
| Macro F1 | **47.24%** |
| Weighted F1 | 52.45% |

**How to interpret these results:** the model demonstrates a working predictive pipeline, but its measured performance is moderate and leaves room for improvement. These figures describe the Random Forest classifier on its temporal test set; they are **not** an accuracy score for the entire Bawader platform. Predictions should be treated as analytical estimates, not guaranteed market outcomes.

The evaluation also highlights why continued data expansion matters: broader and longer historical coverage can provide richer training examples and support more comprehensive model research.

---

## Engineering and Architecture

Bawader uses a modular architecture that separates the AI pipeline from the user-facing web application.

| Component | Responsibility | Main technologies |
|---|---|---|
| AI and analytics | Data collection, preprocessing, NLP, feature engineering, scoring, prediction, SHAP, and discovery | Python |
| API layer | Communication between the web application and analytical services | FastAPI, REST, JSON |
| Web application | Authentication, presentation, user interactions, dashboards, and reports | ASP.NET Core MVC, C# |
| Database | Persistent storage for application and analytical data | Microsoft SQL Server |
| AI database connectivity | Python-to-SQL Server communication | pyodbc, ODBC Driver 18 |
| Web database connectivity | Application data access | Entity Framework Core |

### AI and NLP technologies

- **VADER:** sentiment analysis.
- **Sentence-Transformers:** semantic similarity and relevance assessment.
- **Scikit-learn:** machine-learning workflows and Random Forest.
- **XGBoost:** model comparison and experimentation.
- **SHAP:** prediction explainability.
- **FastAPI:** REST API endpoints connecting the AI component to the web application.

The contextual AI Assistant uses **Gemini** to explain trend information and respond to user questions. It complements the analytical experience; it does not determine or replace the Random Forest prediction.

### Reliability and data handling

The documented workflow includes external-service failure handling and data-integrity checks. Incomplete observations and duplicate records are excluded in the documented data-integrity workflow.

This structure provides a maintainable foundation for extending the platform's data sources, analytical methods, and user-facing capabilities.

---

## Testing and Implementation Highlights

The project was tested across the AI analytical component, the ASP.NET Core MVC application, and their integration through FastAPI and SQL Server.

The report documents **14 test cases: 13 functional and one non-functional. All 14 passed** after identified issues were corrected and retested.

Testing covered areas including:

- Keyword validation and Google Trends data integrity.
- NLP processing, sentiment analysis, and semantic relevance.
- Feature engineering across the active data sources.
- Prediction output and SHAP explanation integration.
- Asynchronous analysis feedback.
- PDF and CSV report generation and export.
- Report history and notifications.
- Scheduled trend updates and automatic discovery.
- External-service failure handling.

A notable implementation result was the successful feature-engineering update of **12,006 records** across the active sources:

| Source | Records updated |
|---|---:|
| Google Trends | 10,380 |
| News API | 677 |
| YouTube | 949 |
| **Total** | **12,006** |

These figures represent records updated during the documented test execution, not the total volume of all data available on those platforms.

---

## Future Roadmap

Bawader is a foundation that can grow into a richer market-intelligence platform. The next stage is not simply to add more features; it is to strengthen the evidence behind every insight and make the platform more useful in real market scenarios.

### 1. Broader data coverage and richer market signals

We plan to expand the data ecosystem by integrating additional reliable sources, such as e-commerce platforms, product-review websites, and social media platforms, subject to API availability, access permissions, and data quality.

**Why this matters:** more diverse and sufficiently frequent observations can improve topic coverage, reveal signals that a single source may miss, and help distinguish short-lived attention spikes from broader market momentum. Where reliable commercial or sales-related data is available, it could add a valuable connection between public interest and actual market activity.

### 2. Deeper historical data and trend tracking

We aim to accumulate longer and more consistent historical records.

**Why this matters:** a richer time series can support stronger seasonal analysis, more meaningful month-over-month and year-over-year comparisons, and better-informed model development. It can also help users understand whether a trend is genuinely accelerating, following a recurring seasonal pattern, or losing momentum.

### 3. More advanced prediction experiments

Future iterations will explore additional machine-learning algorithms and forecasting techniques, richer feature sets, expanded training data, and alternative prediction horizons.

**Why this matters:** systematic experimentation and temporal evaluation can help improve predictive performance and assess which methods work best for different trend categories and market conditions.

### 4. Smarter automatic discovery

We plan to broaden candidate discovery and improve evidence collection while preserving multi-source qualification.

**Why this matters:** wider source coverage and stronger evidence collection can increase the range of candidates the system can evaluate, while maintaining a focus on relevance and supporting information rather than simply maximizing the number of detected topics.

### 5. From insights to marketing action

Potential enhancements include trend-based marketing recommendations such as target-audience suggestions, campaign ideas, and suitable marketing channels. Product availability information and links to relevant commercial platforms could also connect trend discovery with practical next steps.

**Why this matters:** this would extend Bawader from explaining market signals toward helping users consider what actions those signals may support.

### 6. A more personalized AI Assistant

Planned improvements include comparisons between multiple trends, personalized analytical summaries, and adjustable explanation depth—from quick summaries to detailed interpretations.

### 7. Expanded notifications

Personalized email notifications could complement the existing in-app notification experience, allowing users to follow relevant trends without continuously checking the platform.

### 8. Production deployment and scalability

A permanent cloud-based deployment, supported by secure database management, monitoring, automated backups, and scalable infrastructure, is a key next step.

**Why this matters:** permanent deployment would make the platform more consistently accessible and allow its performance, reliability, and scalability to be evaluated under real-world operating conditions.

---

## Current Scope and Transparency

We believe a credible analytical product should communicate not only what it can do, but also what still needs to improve.

The current implementation is an academic prototype, and several opportunities remain:

- **Predictive performance:** the reported Random Forest test results are moderate. Further model development and broader historical data are important next steps.
- **Data coverage:** the system depends on the availability, completeness, and limitations of external providers. Broader coverage is planned.
- **Discovery qualification:** during the documented verification runs, no candidate met the configured multi-source evidence threshold. This reflects the strict qualification conditions and available evidence in those runs, not a failure of the discovery execution mechanism.
- **Processing time:** a full sequential update across 59 keywords was estimated at approximately 1 to 4.5 hours. Pipeline optimization is a future priority.
- **Keyword understanding:** residual semantic ambiguity and unrecognized product names remain areas for improvement.
- **Historical coverage:** limited historical records constrain long-term comparisons and model research.
- **Deployment:** the application was tested locally or through ngrok and has not yet been deployed to a permanent production server.
- **External AI dependency:** the contextual AI Assistant depends on an external service and its usage quota; temporary unavailability does not replace or invalidate the core machine-learning prediction pipeline.
- **Further evaluation:** broader user-acceptance, usability, and scalability evaluations remain future work.

These are defined development opportunities that provide a clear direction for the next iteration of Bawader.

---

## Project Structure

The implementation is organized around three main parts:

```text
Bawader/
├── AI/
│   ├── analysis/       # Trend analysis and scoring
│   ├── api/            # FastAPI services
│   ├── collectors/     # External data collection
│   ├── database/       # Database connectivity and SQL operations
│   ├── ml/             # Model training, evaluation and prediction
│   ├── models/         # Saved machine-learning artifacts
│   ├── pipeline/       # Analytical and discovery workflows
│   └── processing/     # NLP, sentiment and relevance processing
│
├── TrendPredictionWeb/ # ASP.NET Core MVC web application
│
└── Database/           # SQL Server database resources
```

*This is a conceptual overview of the main components documented in the project report. Refer to the repository contents for the exact file and folder names.*

---

## Getting Started

Bawader combines a Python analytical service, an ASP.NET Core MVC application, and Microsoft SQL Server. Running the complete system therefore requires configuring each component and its connections.

### Prerequisites

- Python environment compatible with the project's AI dependencies.
- .NET SDK compatible with the web application.
- Microsoft SQL Server.
- API credentials and access for the configured external data providers:
  - Google Trends data access.
  - News API.
  - YouTube Data API.

### Configuration

Before running the application:

1. Configure the SQL Server connection for the AI and web components.
2. Add the required external API credentials using your local configuration or environment variables.
3. Install the Python dependencies specified by the project.
4. Configure and run the FastAPI analytical service.
5. Configure and run the ASP.NET Core MVC web application.
6. Verify that both components can access the shared database and communicate through the configured API endpoints.

**Note:** Exact run commands and configuration keys depend on the repository's included project files. Do not commit API keys, passwords, connection strings, or other secrets to source control.

---

## Academic Context

Bawader was developed as a Bachelor's graduation project in the **Department of Computer Science, College of Computer, Qassim University, Saudi Arabia (1447 AH / 2026)**.

**Project supervisor:** Dr. Ibrahim Alsikaiti

### Project Team

- Razan Al-rasheed
- Reema Al-resheedi
- Shadw Al-yahya
- Amsha Al-rashidi
- Nada Al-khiyari

---

## Closing Note

Bawader brings together data engineering, natural language processing, machine learning, explainable AI, and full-stack development to address a real challenge: making sense of fast-moving market interest.

The current system establishes an integrated foundation for discovering, analyzing, and predicting trends. With broader data coverage, deeper historical records, continued model evaluation, and production deployment, Bawader has a clear path toward becoming a more comprehensive market-intelligence solution.

**Bawader — Discover the signals. Understand the momentum. Anticipate what comes next.**
