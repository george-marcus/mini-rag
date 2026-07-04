export interface SignalResponse {
  signal: string;
  [key: string]: unknown;
}

export interface UserInfo {
  user_id: string;
  username: string;
  roles: string[];
}

export interface LoginRequest {
  username: string;
  password: string;
}

export interface RegisterRequest {
  username: string;
  password: string;
}

export interface ProcessRequest {
  fileId?: string | null;
  chunkSize: number;
  overlapSize: number;
  doReset: number;
}

export interface PushRequest {
  doReset: number;
}

export interface ProjectSummary {
  project_id?: number;
  project_uuid: string;
  required_permission?: string | null;
  created_at: string;
  updated_at?: string | null;
}

export interface ProjectListResponse {
  projects: ProjectSummary[];
  total_pages: number;
  page: number;
}

export interface AdminProjectSummary {
  project_uuid: string;
  owner_user_id?: string | null;
  required_permission?: string | null;
  created_at: string;
  updated_at?: string | null;
}

export interface AdminProjectListResponse {
  projects: AdminProjectSummary[];
  total_pages: number;
  page: number;
}

export interface CreateProjectResponse {
  project_uuid: string;
  required_permission?: string | null;
  created_at: string;
}

export interface AssetSummary {
  asset_id: number;
  asset_uuid: string;
  asset_name: string;
  asset_type: string;
  asset_size: number;
  required_permission?: string | null;
  created_at: string;
}

export interface AssetListResponse {
  project_uuid: string;
  assets: AssetSummary[];
}

export interface ChunkSummary {
  chunk_id: number;
  chunk_uuid: string;
  chunk_order: number;
  asset_id: number;
  text: string;
  metadata?: string | null;
  created_at: string;
}

export interface ChunkListResponse {
  project_uuid: string;
  chunks: ChunkSummary[];
  total: number;
  page: number;
  page_size: number;
  total_pages: number;
}

export interface UserSummary {
  user_id: string;
  username: string;
  roles: string[];
}

export interface UserListResponse {
  users: UserSummary[];
}

export interface SearchRequest {
  text: string;
  limit: number;
}

export interface ChatRequest {
  text: string;
  limit: number;
  conversationId?: string | null;
}

export interface SearchResultItem {
  text: string;
  score: number;
  chunk_id?: string;
  source?: string;
}

export interface Citation {
  [key: string]: unknown;
}

export interface AnswerResponse {
  signal: string;
  answer: string;
  conversation_id: string;
  citations: Citation[];
}

export type StreamEvent =
  | { type: 'token'; text: string }
  | { type: 'done'; conversation_id: string; citations: Citation[] }
  | { type: 'error'; signal: string };
