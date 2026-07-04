import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { apiUrl, readCookie } from '../models/api';
import { SignalResponse, SearchRequest, ChatRequest, AnswerResponse, StreamEvent, ProjectListResponse } from '../models/models';

@Injectable({ providedIn: 'root' })
export class NlpService {
  private http = inject(HttpClient);

  listProjects(page = 1, pageSize = 100): Observable<ProjectListResponse> {
    const params = { page: String(page), pageSize: String(pageSize) };
    return this.http.get<ProjectListResponse>(apiUrl('nlp/projects'), { params });
  }

  search(projectUuid: string, request: SearchRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl(`nlp/index/search/${projectUuid}`), request);
  }

  answer(projectUuid: string, request: ChatRequest): Observable<AnswerResponse> {
    return this.http.post<AnswerResponse>(apiUrl(`nlp/index/answer/${projectUuid}`), request);
  }

  answerStream(projectUuid: string, request: ChatRequest): Observable<StreamEvent> {
    return new Observable<StreamEvent>((subscriber) => {
      const controller = new AbortController();
      const csrf = readCookie('XSRF-TOKEN');

      fetch(apiUrl(`nlp/index/answer/stream/${projectUuid}`), {
        method: 'POST',
        credentials: 'include',
        signal: controller.signal,
        headers: {
          'Content-Type': 'application/json',
          Accept: 'text/event-stream',
          ...(csrf ? { 'X-CSRF-TOKEN': csrf } : {}),
        },
        body: JSON.stringify(request),
      })
        .then(async (response) => {
          if (!response.ok || !response.body) {
            subscriber.error(new Error(`Stream failed with status ${response.status}`));
            return;
          }

          const reader = response.body.getReader();
          const decoder = new TextDecoder();
          let buffer = '';

          for (;;) {
            const { value, done } = await reader.read();
            if (done) {
              break;
            }
            buffer += decoder.decode(value, { stream: true });

            let boundary = buffer.indexOf('\n\n');
            while (boundary !== -1) {
              const frame = buffer.slice(0, boundary);
              buffer = buffer.slice(boundary + 2);
              const event = parseFrame(frame);
              if (event) {
                subscriber.next(event);
              }
              boundary = buffer.indexOf('\n\n');
            }
          }
          subscriber.complete();
        })
        .catch((err) => {
          if (!controller.signal.aborted) {
            subscriber.error(err);
          }
        });

      return () => controller.abort();
    });
  }
}

function parseFrame(frame: string): StreamEvent | null {
  let event = 'message';
  const dataLines: string[] = [];

  for (const line of frame.split('\n')) {
    if (line.startsWith('event:')) {
      event = line.slice(6).trim();
    } else if (line.startsWith('data:')) {
      dataLines.push(line.slice(5).trim());
    }
  }

  if (dataLines.length === 0) {
    return null;
  }

  let payload: Record<string, unknown> = {};
  try {
    payload = JSON.parse(dataLines.join('\n'));
  } catch {
    payload = {};
  }

  if (event === 'token') {
    return { type: 'token', text: String(payload['text'] ?? '') };
  }
  if (event === 'done') {
    return {
      type: 'done',
      conversation_id: String(payload['conversation_id'] ?? ''),
      citations: (payload['citations'] as Record<string, unknown>[]) ?? [],
    };
  }
  return { type: 'error', signal: String(payload['signal'] ?? 'rag_answer_error') };
}
