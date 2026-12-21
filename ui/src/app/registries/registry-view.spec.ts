import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';

import { PriorAuthKaleidoClient } from '../kaleido/services/kaleido-client';
import { RegistryView } from './registry-view';

describe('RegistryView', () => {
    it('does not target internal services and treats empty caller discovery as normal', async () => {
        const get = vi.fn().mockResolvedValue({ value: { services: [] }, etag: null, notModified: false });
        const invalidate = vi.fn();
        await TestBed.configureTestingModule({
            imports: [RegistryView],
            providers: [{
                provide: PriorAuthKaleidoClient,
                useValue: { client: { registry: { get, invalidate } } }
            }]
        }).compileComponents();
        const fixture = TestBed.createComponent(RegistryView);
        fixture.detectChanges();
        await vi.waitFor(() => expect(fixture.componentInstance.loading()).toBe(false));
        fixture.detectChanges();

        const names = get.mock.calls.map(([options]) => options.serviceName);
        expect(names).toContain('intake');
        expect(names).toContain('radiology');
        expect(names).not.toContain('provider');
        expect(names).not.toContain('configuration');
        expect(fixture.nativeElement.textContent).toContain('No capabilities are visible to this account.');
        expect(fixture.nativeElement.querySelector('[role="alert"]')).toBeNull();
        expect(invalidate).not.toHaveBeenCalled();
        await fixture.componentInstance.refresh();
        expect(get).toHaveBeenCalledTimes(names.length * 2);
        expect(invalidate).not.toHaveBeenCalled();
    });
});
