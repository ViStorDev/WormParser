#!/usr/bin/env python3
"""
Тестовий скрипт для перевірки вебхуків WormParser
Включає:
1. Flask сервер для прийому вебхуків
2. Клієнт для тестування асинхронного парсингу
"""

from flask import Flask, request, jsonify
import requests
import time
from datetime import datetime
from threading import Thread
import json

# ==================== WEBHOOK СЕРВЕР ====================

app = Flask(__name__)

# Зберігаємо отримані посилання
received_links = []

@app.route('/webhook', methods=['POST'])
def webhook_handler():
    """Обробник вебхука від WormParser"""
    try:
        # Перевіряємо API ключ (якщо потрібно)
        api_key = request.headers.get('X-API-KEY')
        
        # Отримуємо дані посилання
        data = request.get_json()
        
        # Додаємо timestamp
        data['received_at'] = datetime.now().isoformat()
        received_links.append(data)
        
        # Виводимо в консоль
        print(f"[{datetime.now().strftime('%H:%M:%S')}] ✅ Отримано посилання #{len(received_links)}:")
        print(f"  URL: {data.get('url', 'N/A')}")
        print(f"  Title: {data.get('title', 'N/A')}")
        print(f"  Text Length: {len(data.get('text', ''))} символів")
        print(f"  API Key: {api_key if api_key else 'Немає'}")
        print("-" * 60)
        
        return jsonify({"status": "success", "message": "Link received"}), 200
    
    except Exception as e:
        print(f"❌ Помилка обробки вебхука: {e}")
        return jsonify({"status": "error", "message": str(e)}), 500


@app.route('/stats', methods=['GET'])
def stats():
    """Статистика отриманих посилань"""
    return jsonify({
        "total_links": len(received_links),
        "links": received_links
    })


@app.route('/clear', methods=['POST'])
def clear():
    """Очистити список отриманих посилань"""
    global received_links
    count = len(received_links)
    received_links = []
    return jsonify({"status": "success", "cleared": count})


def run_webhook_server(port=8888):
    """Запуск Flask серверу для прийому вебхуків"""
    print(f"🚀 Webhook сервер запущено на http://localhost:{port}/webhook")
    print(f"📊 Статистика доступна на http://localhost:{port}/stats")
    print("-" * 60)
    app.run(host='0.0.0.0', port=port, debug=False, use_reloader=False)


# ==================== ТЕСТОВИЙ КЛІЄНТ ====================

class WormParserClient:
    """Клієнт для тестування WormParser API"""
    
    def __init__(self, base_url="http://localhost:5000"):
        self.base_url = base_url
        self.session = requests.Session()
    
    def test_sync_parse(self, url, max_depth=1, max_links=10):
        """Синхронний парсинг (для невеликих сайтів)"""
        print(f"\n📝 Тестування синхронного парсингу: {url}")
        
        params = {
            "url": url,
            "maxDepth": max_depth,
            "maxLinks": max_links,
            "isClean": True
        }
        
        try:
            response = self.session.get(
                f"{self.base_url}/parser/siteSummary",
                params=params,
                timeout=60
            )
            response.raise_for_status()
            
            results = response.json()
            print(f"✅ Знайдено {len(results)} сторінок")
            for idx, item in enumerate(results[:3], 1):
                print(f"  {idx}. {item.get('url', 'N/A')}")
            
            return results
        
        except Exception as e:
            print(f"❌ Помилка: {e}")
            return None
    
    def test_async_parse_with_webhook(self, url, webhook_url, api_key=None, max_depth=2, max_links=50):
        """Асинхронний парсинг з вебхуком"""
        print(f"\n🔄 Тестування асинхронного парсингу з вебхуком")
        print(f"   Сайт: {url}")
        print(f"   Webhook: {webhook_url}")
        
        params = {
            "url": url,
            "maxDepth": max_depth,
            "maxLinks": max_links,
            "webhookUrl": webhook_url,
            "isClean": True,
            "sleepTime": 0
        }
        
        if api_key:
            params["tempApiKey"] = api_key
        
        try:
            # Відправляємо запит на парсинг
            response = self.session.get(
                f"{self.base_url}/parser/siteSummary",
                params=params,
                timeout=10
            )
            response.raise_for_status()
            
            message = response.text
            print(f"✅ Запит відправлено: {message}")
            print("⏳ Очікуємо вебхуки...")
            
            return True
        
        except Exception as e:
            print(f"❌ Помилка: {e}")
            return False
    
    def create_async_job(self, url, webhook_url=None, max_depth=3, max_links=100):
        """Створити асинхронне завдання через Job Queue"""
        print(f"\n🎯 Створення асинхронного завдання")
        print(f"   Сайт: {url}")
        
        payload = {
            "url": url,
            "maxDepth": max_depth,
            "maxLinks": max_links,
            "webhookUrl": webhook_url,
            "isClean": True
        }
        
        try:
            response = self.session.post(
                f"{self.base_url}/parser/siteSummary/async",
                json=payload,
                timeout=10
            )
            response.raise_for_status()
            
            result = response.json()
            job_id = result.get('jobId')
            print(f"✅ Завдання створено: {job_id}")
            print(f"   Статус: {result.get('status')}")
            
            return job_id
        
        except Exception as e:
            print(f"❌ Помилка: {e}")
            return None
    
    def check_job_status(self, job_id):
        """Перевірити статус завдання"""
        try:
            response = self.session.get(
                f"{self.base_url}/parser/jobs/{job_id}",
                timeout=10
            )
            response.raise_for_status()
            
            result = response.json()
            status = result.get('status')
            progress = result.get('progress', 0)
            
            print(f"📊 Завдання {job_id}: {status} ({progress}%)")
            
            return result
        
        except Exception as e:
            print(f"❌ Помилка: {e}")
            return None
    
    def get_statistics(self):
        """Отримати статистику черги"""
        try:
            response = self.session.get(
                f"{self.base_url}/parser/jobs/statistics",
                timeout=10
            )
            response.raise_for_status()
            
            stats = response.json()
            print("\n📈 Статистика черги:")
            print(f"   Всього завдань: {stats.get('totalJobs', 0)}")
            print(f"   В черзі: {stats.get('pendingJobs', 0)}")
            print(f"   Виконується: {stats.get('runningJobs', 0)}")
            print(f"   Завершено: {stats.get('completedJobs', 0)}")
            print(f"   Помилок: {stats.get('failedJobs', 0)}")
            
            return stats
        
        except Exception as e:
            print(f"❌ Помилка: {e}")
            return None


# ==================== ГОЛОВНА ФУНКЦІЯ ====================

def main():
    """Головна функція для запуску тестів"""
    
    print("=" * 60)
    print("🧪 WormParser Webhook Test Suite")
    print("=" * 60)
    
    # Запускаємо webhook сервер в окремому потоці
    webhook_port = 8888
    webhook_thread = Thread(target=run_webhook_server, args=(webhook_port,), daemon=True)
    webhook_thread.start()
    
    # Чекаємо поки сервер запуститься
    time.sleep(2)
    
    # Ініціалізуємо клієнт
    client = WormParserClient(base_url="http://localhost:5000")
    webhook_url = f"http://host.docker.internal:{webhook_port}/webhook"  # Для Docker
    # webhook_url = f"http://localhost:{webhook_port}/webhook"  # Для локального тестування
    
    # Меню вибору тесту
    print("\n🎯 Оберіть тест:")
    print("1. Синхронний парсинг (швидкий тест)")
    print("2. Асинхронний парсинг з вебхуком (рекомендовано)")
    print("3. Створити Job через Job Queue API")
    print("4. Переглянути статистику черги")
    print("5. Запустити всі тести послідовно")
    
    choice = input("\nВаш вибір (1-5): ").strip()
    
    if choice == "1":
        # Тест 1: Синхронний парсинг
        client.test_sync_parse("https://example.com", max_depth=1, max_links=10)
    
    elif choice == "2":
        # Тест 2: Асинхронний з вебхуком
        test_url = input("Введіть URL для парсингу (або Enter для example.com): ").strip()
        if not test_url:
            test_url = "https://example.com"
        
        client.test_async_parse_with_webhook(
            url=test_url,
            webhook_url=webhook_url,
            api_key="test-api-key-123",
            max_depth=2,
            max_links=20
        )
        
        print("\n⏳ Очікую 30 секунд для отримання вебхуків...")
        time.sleep(30)
        
        print(f"\n📊 Результати: отримано {len(received_links)} посилань")
    
    elif choice == "3":
        # Тест 3: Job Queue
        test_url = input("Введіть URL для парсингу (або Enter для example.com): ").strip()
        if not test_url:
            test_url = "https://example.com"
        
        job_id = client.create_async_job(
            url=test_url,
            webhook_url=webhook_url,
            max_depth=3,
            max_links=50
        )
        
        if job_id:
            print("\n⏳ Перевіряю статус кожні 5 секунд...")
            for i in range(12):  # 1 хвилина
                time.sleep(5)
                result = client.check_job_status(job_id)
                
                if result and result.get('status') in ['Completed', 'Failed', 'Cancelled']:
                    print(f"\n✅ Завдання завершено!")
                    print(f"   Знайдено результатів: {len(result.get('results', []))}")
                    break
    
    elif choice == "4":
        # Тест 4: Статистика
        client.get_statistics()
    
    elif choice == "5":
        # Запуск всіх тестів
        print("\n🚀 Запуск всіх тестів...\n")
        
        # Тест 1
        client.test_sync_parse("https://example.com", max_depth=1, max_links=5)
        time.sleep(2)
        
        # Тест 2
        client.get_statistics()
        time.sleep(2)
        
        # Тест 3
        job_id = client.create_async_job(
            url="https://example.com",
            webhook_url=webhook_url,
            max_depth=2,
            max_links=10
        )
        time.sleep(5)
        
        if job_id:
            client.check_job_status(job_id)
        
        client.get_statistics()
    
    else:
        print("❌ Невірний вибір!")
    
    print("\n" + "=" * 60)
    print("✅ Тестування завершено!")
    print(f"📊 Отримано вебхуків: {len(received_links)}")
    print("=" * 60)
    
    # Тримаємо webhook сервер активним
    if choice in ["2", "3", "5"]:
        print("\n💡 Webhook сервер продовжує працювати...")
        print("   Натисніть Ctrl+C для виходу")
        try:
            while True:
                time.sleep(1)
        except KeyboardInterrupt:
            print("\n👋 До побачення!")


if __name__ == "__main__":
    main()
