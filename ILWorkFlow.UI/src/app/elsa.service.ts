import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

// DEV ONLY: the API no longer checks the signature (the company gateway does), so any key works here.
// In production the company sign-in issues the token and this file must not ship.
export const DEV_CONFIG = {
  adminUser: 'admin',
  signingKey: 'dev-only-user-token-signing-key-change-me-0123456789',
};

export interface ElsaUser { id: string; name: string; role?: string; }
export type Scope = 'assigned' | 'available' | 'history' | 'all';

@Injectable({ providedIn: 'root' })
export class ElsaService {
  private http = inject(HttpClient);
  /** POST /api/v1/users/get, as the admin (identified by name: the admin's ID is not known before the list). */
  async getUsers(): Promise<ElsaUser[]> {
    const token = await this.createUserToken({ id: '', name: DEV_CONFIG.adminUser });
    // Dev user picker: the first 100 users by name (the API pages every list; 100 is its largest page).
    return camel(unwrap(await firstValueFrom(this.http.post<any>('/api/v1/users/get', { page_size: 100 }, { headers: this.auth(token) }))))?.items ?? [];
  }

  /** Builds the HS256 token that UserTokenAuthentication accepts: "uid" when known, else "name". */
  async createUserToken(user: ElsaUser): Promise<string> {
    const now = Math.floor(Date.now() / 1000);
    const enc = (o: object) => b64url(new TextEncoder().encode(JSON.stringify(o)));
    const who = user.id ? { uid: user.id, name: user.name } : { name: user.name };
    const unsigned = `${enc({ alg: 'HS256', typ: 'JWT' })}.${enc({ ...who, iat: now, exp: now + 3600 })}`;
    const key = await crypto.subtle.importKey('raw', new TextEncoder().encode(DEV_CONFIG.signingKey),
      { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const sig = await crypto.subtle.sign('HMAC', key, new TextEncoder().encode(unsigned));
    return `${unsigned}.${b64url(new Uint8Array(sig))}`;
  }

  /** POST /api/v1/instance-management/tasks — scope: assigned | available | history | all. */
  async getTasks(token: string, scope: Scope, statusFilter = ''): Promise<any[]> {
    // "assigned" also returns completed history (paged); show only open work for the inbox tabs.
    // A chosen status chip overrides that default.
    const status = statusFilter || (scope === 'assigned' ? 'Assigned' : scope === 'available' ? 'Available' : null);
    const res = await firstValueFrom(this.http.post<any>('/api/v1/instance-management/tasks',
      { scope, status }, { headers: this.auth(token) }));
    return camel(unwrap(res)).items ?? [];
  }

  /** POST /api/v1/instance-management/tasks/get — detail with actions, allowed_actions, revision and data. */
  async getTask(token: string, id: string): Promise<any> {
    return camel(unwrap(await firstValueFrom(this.http.post<any>('/api/v1/instance-management/tasks/get', { task_id: id }, { headers: this.auth(token) }))));
  }

  /** POST /api/v1/instance-management/tasks/events — task history. */
  async getEvents(token: string, id: string): Promise<any[]> {
    const res = await firstValueFrom(this.http.post<any>('/api/v1/instance-management/tasks/events', { task_id: id, page_size: 50 }, { headers: this.auth(token) }));
    return camel(unwrap(res)).items ?? [];
  }

  claimTask(token: string, task: any): Promise<any> { return this.command(token, task, 'claim'); }
  releaseTask(token: string, task: any): Promise<any> { return this.command(token, task, 'release'); }

  assignTask(token: string, task: any, userId: string, reason = ''): Promise<any> {
    return this.command(token, task, 'assign', { user_id: userId, ...(reason ? { reason } : {}) });
  }

  /** Press a stage button: POST /api/v1/instance-management/actions on the task's workflow instance (its reference is the
   *  instance number), with the instance's current row_version. A requester's correction is a save, not a button. */
  async completeTask(token: string, task: any, actionKey: string, data: any = {}): Promise<any> {
    const headers = this.auth(token);
    const instance = unwrap(await firstValueFrom(this.http.post<any>('/api/v1/workflow-instances/get',
      { instance_number: task.reference }, { headers })));
    return firstValueFrom(this.http.post('/api/v1/instance-management/actions', {
      instance_number: task.reference, action_key: actionKey,
      remark: data?.reason ?? data?.comment ?? null, row_version: instance.row_version,
    }, { headers }));
  }

  /** Commands answer 202 (accepted), 400 (bad action or data), 404, or 409 (the task changed: reload and retry). */
  private command(token: string, task: any, name: string, body: object = {}): Promise<any> {
    return firstValueFrom(this.http.post(`/api/v1/instance-management/tasks/${name}`,
      { task_id: task.id, expected_revision: task.revision, operation_id: crypto.randomUUID(), ...body }, { headers: this.auth(token) }));
  }

  private auth(token: string) { return new HttpHeaders({ Authorization: `Bearer ${token}` }); }
}

/** /api/* responses are wrapped as { trace_id, messages, data }; return the inner payload. */
function unwrap(res: any): any {
  return res && typeof res === 'object' && 'trace_id' in res && 'data' in res ? res.data : res;
}

/** /api/* responses are snake_case; the components use camelCase. Ticket attributes (`data`) are left as-is. */
function camel(v: any): any {
  if (Array.isArray(v)) return v.map(camel);
  if (v && typeof v === 'object') {
    return Object.fromEntries(Object.entries(v).map(([k, val]) =>
      [k.replace(/_([a-z0-9])/g, (_, c) => c.toUpperCase()), k === 'data' ? val : camel(val)]));
  }
  return v;
}

function b64url(bytes: Uint8Array): string {
  let s = '';
  bytes.forEach(b => (s += String.fromCharCode(b)));
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}
