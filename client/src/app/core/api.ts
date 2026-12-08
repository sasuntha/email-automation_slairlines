import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { MatSnackBar } from '@angular/material/snack-bar';

@Injectable({ providedIn: 'root' })
export class Api {
  private http = inject(HttpClient);

  get<T>(url: string, params?: Record<string, string | number | boolean | null | undefined>) {
    let httpParams = new HttpParams();
    if (params) {
      for (const [key, value] of Object.entries(params)) {
        if (value !== undefined && value !== null) httpParams = httpParams.set(key, String(value));
      }
    }
    return this.http.get<T>(`/api${url}`, { params: httpParams });
  }

  post<T>(url: string, body?: unknown, headers?: Record<string, string>) {
    return this.http.post<T>(`/api${url}`, body ?? {}, headers ? { headers } : undefined);
  }

  put<T>(url: string, body?: unknown) {
    return this.http.put<T>(`/api${url}`, body ?? {});
  }

  delete<T>(url: string) {
    return this.http.delete<T>(`/api${url}`);
  }
}

@Injectable({ providedIn: 'root' })
export class Toast {
  private snack = inject(MatSnackBar);

  success(message: string): void {
    this.snack.open(message, 'OK', { duration: 3500, panelClass: 'toast-success' });
  }

  error(message: string): void {
    this.snack.open(message, 'Dismiss', { duration: 6000, panelClass: 'toast-error' });
  }
}
