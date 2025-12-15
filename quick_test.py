#!/usr/bin/env python3
"""
Швидкий тест парсера на реальному сайті з вебхуками
"""

from flask import Flask, request, jsonify
import requests
import time
from datetime import datetime
from threading import Thread

# ==================== WEBHOOK СЕРВЕР ====================

app = Flask(__name__)
received_links = []

@app.route('/webhook', methods=['POST'])
def webhook_handler():
    """Обробник вебхука"""
    try:
        data = request.get_json()
        data['received_at'] = datetime.now().isoformat()
        received_links.append(data)
        
        print(f"\n[{datetime.now().strftime('%H:%M:%S')}] ✅ Посилання #{len(received_links)}:")
        print(f"  URL: {data.get('url', 'N/A')}")
        print(f"  Title: {data.get('title', 'N/A')[:80]}")
        print(f"  Text: {len(data.get('text', ''))} символів")
        
        return jsonify({"status": "success"}), 200
    except Exception as e:
        print(f"❌ Помилка: {e}")
        return jsonify({"status": "error"}), 500

def run_server():
    """Запуск серверу"""
    app.run(host='0.0.0.0', port=8888, debug=False, use_reloader=False)

# ==================== ГОЛОВНА ФУНКЦІЯ ====================

def main():
    print("=" * 70)
    print("🧪 WormParser - Тест на реальному сайті")
    print("=" * 70)
    
    # Запускаємо webhook сервер
    server_thread = Thread(target=run_server, daemon=True)
    server_thread.start()
    time.sleep(2)
    
    print("\n🚀 Webhook сервер запущено на http://localhost:8888/webhook")
    
    # Вводимо URL для тестування
    test_url = input("\n📝 Введіть URL сайту для парсингу: ").strip()
    if not test_url:
        test_url = "https://www.python.org"
        print(f"   Використовую за замовчуванням: {test_url}")
    
    # Параметри парсингу
    max_depth = input("📊 Глибина парсингу (1-5, Enter=2): ").strip()
    max_depth = int(max_depth) if max_depth else 2
    
    max_links = input("🔗 Макс. кількість посилань (Enter=30): ").strip()
    max_links = int(max_links) if max_links else 30
    
    use_dynamic = input("🌐 Використовувати Playwright для JS? (y/N): ").strip().lower() == 'y'
    
    print("\n" + "=" * 70)
    print(f"🔍 Запускаю парсинг:")
    print(f"   URL: {test_url}")
    print(f"   Глибина: {max_depth}")
    print(f"   Макс. посилань: {max_links}")
    print(f"   Playwright: {'Так' if use_dynamic else 'Ні'}")
    print("=" * 70)
    
    # Формуємо запит до WormParser
    parser_url = "http://localhost:5000/parser/siteSummary"
    
    # Для Docker контейнера використовуємо host.docker.internal
    webhook_url = "http://host.docker.internal:8888/webhook"
    
    # Правильний формат для async API
    payload = {
        "urls": [test_url],  # Масив URLs
        "maxLinks": max_links,
        "webhookUrl": webhook_url,
        "isClean": True,
        "useDynamicRendering": use_dynamic,
        "sleepTime": 0,
        "maxExec": 10
    }
    
    try:
        print("\n⏳ Відправляю запит до WormParser...")
        # Використовуємо async API endpoint
        async_url = "http://localhost:5000/parser/siteSummary/async"
        response = requests.post(async_url, json=payload, timeout=10)
        
        if response.status_code == 200:
            print("✅ Запит прийнято! Очікую вебхуки...\n")
            print("-" * 70)
            
            # Чекаємо 60 секунд для отримання вебхуків
            for i in range(60):
                time.sleep(1)
                print(f"\r⏱️  Очікування: {i+1}/60 сек | Отримано: {len(received_links)} посилань", end="", flush=True)
            
            print("\n" + "-" * 70)
            print(f"\n✅ Тест завершено!")
            print(f"📊 Результати:")
            print(f"   Всього отримано: {len(received_links)} посилань")
            
            if received_links:
                print(f"\n📋 Перші 5 посилань:")
                for idx, link in enumerate(received_links[:5], 1):
                    print(f"   {idx}. {link.get('url', 'N/A')}")
                    print(f"      {link.get('title', 'N/A')[:60]}")
            
        else:
            print(f"❌ Помилка: HTTP {response.status_code}")
            print(f"   {response.text}")
    
    except requests.exceptions.Timeout:
        print("❌ Timeout - перевірте чи запущений WormParser контейнер")
    except requests.exceptions.ConnectionError:
        print("❌ Connection Error - WormParser недоступний на http://localhost:5000")
        print("   Запустіть контейнер: docker run -d -p 5000:8080 wormparser:latest")
    except Exception as e:
        print(f"❌ Помилка: {e}")
    
    print("\n" + "=" * 70)
    print("👋 Натисніть Ctrl+C для виходу")
    print("=" * 70)
    
    try:
        while True:
            time.sleep(1)
    except KeyboardInterrupt:
        print("\n\n✅ Завершено!")

if __name__ == "__main__":
    main()
