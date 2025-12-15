#!/usr/bin/env python3
"""
Інтерактивний тест WormParser без обмеження глибини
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
def webhook():
    try:
        data = request.get_json()
        received_links.append(data)
        # Link модель має поля: Url (з великої), Title, Data
        url = data.get('Url') or data.get('url', 'N/A')
        title = data.get('Title') or data.get('title', 'Без назви')
        print(f"\r[{datetime.now().strftime('%H:%M:%S')}] ✅ #{len(received_links)}: {url[:50]} | {title[:40]}", end='', flush=True)
        return jsonify({"ok": True}), 200
    except Exception as e:
        print(f"\n❌ Webhook error: {e}")
        return jsonify({"ok": False}), 500

def run_server():
    app.run(host='0.0.0.0', port=8888, debug=False, use_reloader=False)

# ==================== ГОЛОВНА ФУНКЦІЯ ====================
def main():
    print("=" * 70)
    print("🧪 WormParser - Інтерактивний тест (без обмеження глибини)")
    print("=" * 70)
    
    # Запускаємо webhook сервер
    Thread(target=run_server, daemon=True).start()
    time.sleep(2)
    print("\n🚀 Webhook сервер запущено на http://0.0.0.0:8888/webhook\n")
    
    # Отримуємо параметри від користувача
    test_url = input("📝 URL сайту: ").strip()
    if not test_url:
        test_url = "https://www.python.org"
        print(f"   Використовую: {test_url}")
    
    max_links = input("🔗 Макс. кількість посилань (Enter=100): ").strip()
    max_links = int(max_links) if max_links else 100
    
    use_dynamic = input("🌐 Playwright для JS? (y/N): ").strip().lower() == 'y'
    
    use_webhook = input("📡 Використовувати webhook? (Y/n): ").strip().lower() != 'n'
    
    print("\n" + "=" * 70)
    print(f"🔍 Параметри:")
    print(f"   URL: {test_url}")
    print(f"   Макс. посилань: {max_links}")
    print(f"   Глибина: НЕОБМЕЖЕНА")
    print(f"   Playwright: {'Так' if use_dynamic else 'Ні'}")
    print(f"   Webhook: {'Так' if use_webhook else 'Ні'}")
    print("=" * 70)
    
    # Формуємо запит
    payload = {
        "urls": [test_url],
        "maxLinks": max_links,
        "isClean": True,
        "useDynamicRendering": use_dynamic,
        "maxExec": 10
    }
    
    if use_webhook:
        payload["webhookUrl"] = "http://host.docker.internal:8888/webhook"
    
    try:
        print("\n⏳ Відправляю запит до WormParser...")
        response = requests.post(
            "http://localhost:5000/parser/siteSummary/async",
            json=payload,
            timeout=10
        )
        
        if response.status_code in [200, 202]:
            result = response.json()
            job_id = result.get('jobId')
            
            print(f"✅ Задача створена: {job_id}")
            print(f"   Статус: {result.get('status')}")
            print("\n⏳ Моніторинг виконання...\n")
            
            # Моніторинг виконання
            start_time = time.time()
            last_processed = 0
            
            while True:
                time.sleep(3)
                
                try:
                    status_resp = requests.get(
                        f"http://localhost:5000/parser/jobs/{job_id}",
                        timeout=5
                    )
                    
                    if status_resp.status_code == 200:
                        job_data = status_resp.json()
                        status = job_data.get('status')
                        progress = job_data.get('progress', 0)
                        processed = job_data.get('processedLinks', 0)
                        
                        elapsed = int(time.time() - start_time)
                        
                        if processed > last_processed:
                            print(f"\r⏱️  {elapsed}с | Статус: {status} | Прогрес: {progress}% | Оброблено: {processed} | Вебхуки: {len(received_links)}", end='', flush=True)
                            last_processed = processed
                        
                        if status in ['completed', 'failed', 'cancelled']:
                            print(f"\n\n{'✅' if status == 'completed' else '❌'} Задача {status}!")
                            
                            if status == 'failed':
                                print(f"   Помилка: {job_data.get('errorMessage', 'N/A')}")
                            else:
                                print(f"   Оброблено URL: {processed}")
                                print(f"   Отримано вебхуків: {len(received_links)}")
                                
                                if received_links:
                                    print(f"\n📋 Перші 10 знайдених посилань:")
                                    for idx, link in enumerate(received_links[:10], 1):
                                        url = link.get('Url') or link.get('url', 'N/A')
                                        title = link.get('Title') or link.get('title', 'Без назви')
                                        print(f"   {idx}. {url}")
                                        print(f"      {title[:60]}")
                            break
                
                except requests.exceptions.RequestException:
                    print("\n❌ Помилка перевірки статусу")
                    break
        
        else:
            print(f"❌ Помилка: HTTP {response.status_code}")
            print(f"   {response.text}")
    
    except requests.exceptions.ConnectionError:
        print("❌ WormParser недоступний на http://localhost:5000")
        print("   Запустіть контейнер: docker run -d -p 5000:8080 wormparser:latest")
    except Exception as e:
        print(f"❌ Помилка: {e}")
    
    print("\n" + "=" * 70)
    
    if use_webhook and received_links:
        save = input("\n💾 Зберегти результати в файл? (y/N): ").strip().lower() == 'y'
        if save:
            filename = f"results_{datetime.now().strftime('%Y%m%d_%H%M%S')}.txt"
            with open(filename, 'w', encoding='utf-8') as f:
                for link in received_links:
                    url = link.get('Url') or link.get('url', '')
                    title = link.get('Title') or link.get('title', '')
                    f.write(f"{url}\n")
                    if title:
                        f.write(f"  Title: {title}\n")
                    f.write("\n")
            print(f"✅ Збережено {len(received_links)} посилань в {filename}")
    
    print("\n👋 Завершено!")

if __name__ == "__main__":
    main()
