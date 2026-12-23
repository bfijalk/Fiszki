#!/bin/bash

# Script to test the application in test mode locally
echo "Starting Fiszki application in test mode..."

# AI generation: the fake model by default, so browser tests run offline and free. With OPENROUTER_API_KEY set,
# the real model is used with that key instead (spec ai-generation-availability, "Fake AI model in test mode").
if [ -n "$OPENROUTER_API_KEY" ]; then
    echo "Using OpenRouter API key from environment variable (real model)"
    export OpenRouter__ApiKey="$OPENROUTER_API_KEY"
    export OpenRouter__UseFakeModel=false
else
    echo "No OPENROUTER_API_KEY: AI generation uses the fake model"
    export OpenRouter__UseFakeModel=true
fi

# Send traces and logs to the local monitoring stack (monitoring/compose.yaml): traces to Tempo, logs to Loki.
# Harmless when the stack is not running: the app drops what it cannot send. Set OTEL_EXPORTER_OTLP_ENDPOINT or
# OTEL_EXPORTER_OTLP_LOGS_ENDPOINT yourself to send them elsewhere.
export OTEL_EXPORTER_OTLP_ENDPOINT="${OTEL_EXPORTER_OTLP_ENDPOINT:-http://localhost:4317}"
export OTEL_EXPORTER_OTLP_LOGS_ENDPOINT="${OTEL_EXPORTER_OTLP_LOGS_ENDPOINT:-http://localhost:3100/otlp/v1/logs}"

# Start the application in test mode
dotnet run --project Fiszki.csproj --environment Test --urls "http://localhost:5000" --test-mode &
APP_PID=$!

echo "Application started with PID: $APP_PID"
echo "Waiting for application to start..."

# Wait for the application to be ready
for i in {1..30}; do
    if curl -s http://localhost:5000 > /dev/null 2>&1; then
        echo "Application is ready at http://localhost:5000"
        echo "Test mode is active with in-memory database"
        if [ -n "$OpenRouter__ApiKey" ]; then
            echo "OpenRouter API key configured via environment variable"
        fi
        echo ""
        echo "=== Test Users Available ==="
        echo "1. test@example.com (password: password123) - Basic User (has 3 flashcards)"
        echo "2. admin@example.com (password: admin123) - Admin User (has 1 flashcard)"
        echo "3. demo@example.com (password: demo123) - Demo User (has 2 flashcards)"
        echo "4. empty@example.com (password: empty123) - Basic User (NO flashcards)"
        echo "5. empty2@example.com (password: empty2123) - Basic User (NO flashcards)"
        echo "6. empty3@example.com (password: empty3123) - Basic User (NO flashcards - dedicated for main tests)"
        echo "7. rejectedkey@example.com (password: rejectedkey123) - Basic User whose own OpenRouter key is rejected (AI generation not available)"
        echo ""
        echo "The database is seeded with:"
        echo "- 7 test users with different roles, flashcard counts and keys"
        echo "- 6 sample flashcards with Polish translations"
        echo "- 5 learning progress entries with various review states"
        echo "- 3 users without flashcards for testing empty page scenarios"
        echo ""
        echo "To stop the application, run: kill $APP_PID"
        echo "Or press Ctrl+C to stop this script and kill the application"
        break
    fi
    echo "Attempt $i: Waiting for application..."
    sleep 2
done

# Check if application started successfully
if ! curl -s http://localhost:5000 > /dev/null 2>&1; then
    echo "Failed to start application"
    kill $APP_PID 2>/dev/null
    exit 1
fi

# Keep the script running and handle Ctrl+C
trap 'echo "Stopping application..."; kill $APP_PID 2>/dev/null; exit 0' INT

echo "Application is running. Press Ctrl+C to stop."
wait $APP_PID
