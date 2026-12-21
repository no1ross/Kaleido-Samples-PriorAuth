import { Component, computed, effect, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, startWith } from 'rxjs';

import { ProcessCoordinator } from './process/services/process-coordinator';
import { AuthService } from './auth/auth-service';
import { PriorAuthKaleidoClient } from './kaleido/services/kaleido-client';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  private readonly router = inject(Router);
  private readonly processState = inject(ProcessCoordinator);
  private readonly kaleido = inject(PriorAuthKaleidoClient);
  protected readonly auth = inject(AuthService);

  protected readonly title = signal('Prior Auth UI');

  readonly isProcessRoute =
    signal(this.router.url.startsWith('/process'));

  readonly processId =
    computed(() => this.processState.active()?.processId);

  async signOut(): Promise<void> {
    // The registry is filtered per caller — signing out clears its cached catalog
    // and any in-flight presentation state before redirecting to the authority.
    this.processState.clear();
    this.kaleido.client.registry.invalidate();
    await this.auth.logout();
  }

  exitProcess(): void {
    this.processState.clear();
    void this.router.navigate(['/']);
  }

  constructor() {
    effect(() => {
      if (this.router.navigated && !this.auth.token() &&
          this.router.url !== '/login' && !this.router.url.startsWith('/auth/callback')) {
        this.processState.clear();
        this.kaleido.client.registry.invalidate();
        void this.router.navigateByUrl('/login');
      }
    });
    this.router.events
      .pipe(
        filter(event => event instanceof NavigationEnd),
        map(() => this.router.url.startsWith('/process')),
        startWith(this.router.url.startsWith('/process')))
      .subscribe(isProcessRoute => {
        this.isProcessRoute.set(isProcessRoute);
      });
  }
}
