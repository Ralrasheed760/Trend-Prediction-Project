import pyodbc


def get_connection():
    connection_string = (
        "DRIVER={ODBC Driver 18 for SQL Server};"
<<<<<<< HEAD
        "SERVER=localhost;"
=======
        "SERVER=(localdb)\\MSSQLLocalDB;"
>>>>>>> 7860d0a (Update project changes)
        "DATABASE=TrendPredictionDB_Test;"
        "Trusted_Connection=yes;"
        "TrustServerCertificate=yes;"
    )

    return pyodbc.connect(connection_string)