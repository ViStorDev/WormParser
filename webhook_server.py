#!/usr/bin/env python3
"""
Простий webhook сервер тільки для приймання даних
"""
from flask import Flask, request, jsonify
from datetime import datetime

app = Flask(__name__)
received = []

@app.route('/webhook', methods=['POST'])
def webhook():
    data = request.get_json()
    received.append(data)
    print(f"[{datetime.now().strftime('%H:%M:%S')}] ✅ #{len(received)}: {data.get('url', 'N/A')}")
    return jsonify({"ok": True}), 200

@app.route('/stats', methods=['GET'])
def stats():
    return jsonify({"total": len(received), "links": received})

if __name__ == "__main__":
    print("🚀 Webhook сервер на http://0.0.0.0:8888/webhook")
    app.run(host='0.0.0.0', port=8888, debug=False)
