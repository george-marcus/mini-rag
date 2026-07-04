import { DecimalPipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Citation, ProjectSummary, SearchResultItem } from '../../core/models/models';
import { AuthService } from '../../core/services/auth.service';
import { DataService } from '../../core/services/data.service';
import { NlpService } from '../../core/services/nlp.service';

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  templateUrl: './search.component.html',
  styleUrl: './search.component.css',
})
export class SearchComponent implements OnInit {
  private nlp = inject(NlpService);
  private data = inject(DataService);
  private auth = inject(AuthService);

  readonly isAdmin = this.auth.isAdmin;

  projects = signal<ProjectSummary[]>([]);
  projectUuid: string | null = null;
  doReset = 0;
  searchText = '';
  searchLimit = 5;
  chatText = '';
  chatLimit = 5;
  conversationId = '';

  busy = signal(false);
  streaming = signal(false);
  message = signal<string | null>(null);
  infoResult = signal<string | null>(null);
  results = signal<SearchResultItem[]>([]);
  answer = signal<string>('');
  citations = signal<Citation[]>([]);

  ngOnInit(): void {
    this.nlp.listProjects().subscribe({
      next: (r) => {
        this.projects.set(r.projects);
        if (this.projectUuid === null && r.projects.length) {
          this.projectUuid = r.projects[0].project_uuid;
        }
      },
      error: () => this.projects.set([]),
    });
  }

  stringify(v: unknown): string {
    return JSON.stringify(v, null, 2);
  }

  info(): void {
    if (this.projectUuid === null) {
      return;
    }
    this.message.set(null);
    this.data.info(this.projectUuid).subscribe({
      next: (r) => this.infoResult.set(this.stringify(r)),
      error: (e) => this.message.set(e?.error?.signal ?? 'Info failed'),
    });
  }

  push(): void {
    if (this.projectUuid === null) {
      return;
    }
    this.message.set(null);
    this.data.push(this.projectUuid, { doReset: this.doReset }).subscribe({
      next: (r) => this.infoResult.set(this.stringify(r)),
      error: (e) => this.message.set(e?.error?.signal ?? 'Push failed'),
    });
  }

  search(): void {
    if (this.projectUuid === null) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    this.nlp.search(this.projectUuid, { text: this.searchText, limit: this.searchLimit }).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.results.set(((r as { results?: SearchResultItem[] }).results) ?? []);
      },
      error: (e) => {
        this.busy.set(false);
        this.message.set(e?.error?.signal ?? 'Search failed');
      },
    });
  }

  ask(): void {
    if (this.projectUuid === null) {
      return;
    }
    this.busy.set(true);
    this.answer.set('');
    this.citations.set([]);
    this.message.set(null);
    this.nlp
      .answer(this.projectUuid, this.chatRequest())
      .subscribe({
        next: (r) => {
          this.busy.set(false);
          this.answer.set(r.answer);
          this.citations.set(r.citations ?? []);
          this.conversationId = r.conversation_id;
        },
        error: (e) => {
          this.busy.set(false);
          this.message.set(e?.error?.signal ?? 'Answer failed');
        },
      });
  }

  askStream(): void {
    if (this.projectUuid === null) {
      return;
    }
    this.streaming.set(true);
    this.answer.set('');
    this.citations.set([]);
    this.message.set(null);

    this.nlp.answerStream(this.projectUuid, this.chatRequest()).subscribe({
      next: (ev) => {
        if (ev.type === 'token') {
          this.answer.update((a) => a + ev.text);
        } else if (ev.type === 'done') {
          this.citations.set(ev.citations ?? []);
          this.conversationId = ev.conversation_id;
        } else {
          this.message.set(ev.signal);
        }
      },
      error: (e) => {
        this.streaming.set(false);
        this.message.set(e?.message ?? 'Stream failed');
      },
      complete: () => this.streaming.set(false),
    });
  }

  private chatRequest() {
    return {
      text: this.chatText,
      limit: this.chatLimit,
      conversationId: this.conversationId || null,
    };
  }
}
