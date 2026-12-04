import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';

import { routes } from './app.routes';

describe('Merchant app routes', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient()]
    }).compileComponents();
  });

  it('registers the dashboard route', () => {
    expect(routes).toBeTruthy();
    const shell = routes.find((r) => r.path === '' && r.children);
    expect(shell?.children?.some((c) => c.path === 'dashboard')).toBeTrue();
  });

  it('lazy-loads the auth module', () => {
    const auth = routes.find((r) => r.path === 'auth');
    expect(auth?.loadChildren).toBeDefined();
  });
});