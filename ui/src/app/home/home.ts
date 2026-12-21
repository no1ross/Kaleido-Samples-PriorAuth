import { Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { ProcessCoordinator } from '../process/services/process-coordinator';

@Component({
    selector: 'priorauth-home',
    standalone: true,
    imports: [],
    templateUrl: './home.html',
    styleUrl: './home.scss'
})
export class PriorAuthHome {
    private readonly router = inject(Router);
    readonly process = inject(ProcessCoordinator);
    readonly isStarting = signal(false);
    readonly startError = signal<string | null>(null);

    /**
     * The service creates the process before any searches so every query can carry its ID.
     * Subsequent actions come exclusively from the server's returned Process state.
     */
    async startIntake(): Promise<void> {
        if (this.isStarting()) return;
        this.isStarting.set(true);
        this.startError.set(null);
        try {
            const id = await this.process.start();
            await this.router.navigate(['/process', id]);
        } catch {
            this.startError.set(this.process.error() ?? 'Unable to start an intake.');
        } finally {
            this.isStarting.set(false);
        }
    }

    goToHistory(): void {
        void this.router.navigate(['/history']);
    }
}
