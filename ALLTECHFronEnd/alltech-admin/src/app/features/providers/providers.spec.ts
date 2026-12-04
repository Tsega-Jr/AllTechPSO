import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { IntegrationStatus, ProviderIntegrationDto } from '../../shared/models/provider';
import {
  availabilityActions,
  capabilityRows,
  configurationNeedsApproval,
  isAbsoluteUrl,
  isSupportedAdapter,
  typeLabel
} from './provider-format';
import { ProvidersService } from './providers.service';

function provider(status: IntegrationStatus, overrides: Partial<ProviderIntegrationDto> = {}): ProviderIntegrationDto {
  return {
    id: 'p1', providerCode: 'TELEBIRR', displayName: 'telebirr', providerType: 'MobileMoney',
    status, isConfigured: true, ...overrides
  };
}

const targets = (p: ProviderIntegrationDto) => availabilityActions(p).map(a => a.target);

describe('Provider rules', () => {
  it('accepts only providers with a Payment adapter', () => {
    for (const code of ['AWASH', 'CBEBIRR', 'CYBERSOURCE', 'MPESA', 'TELEBIRR', 'MOCK', 'telebirr', ' mpesa ']) {
      expect(isSupportedAdapter(code)).withContext(code).toBeTrue();
    }
    expect(isSupportedAdapter('PAYPAL')).toBeFalse();
    expect(isSupportedAdapter('')).toBeFalse();
    expect(isSupportedAdapter(null)).toBeFalse();
  });

  it('labels mobile money as Wallet', () => {
    expect(typeLabel('MobileMoney')).toBe('Wallet');
    expect(typeLabel('Bank')).toBe('Bank');
    expect(typeLabel('Card')).toBe('Card');
  });

  it('offers availability changes that fit the current status', () => {
    expect(targets(provider('Inactive'))).toEqual(['Active']);
    expect(targets(provider('Active'))).toEqual(['Maintenance', 'Inactive']);
    expect(targets(provider('Degraded'))).toEqual(['Active', 'Maintenance', 'Inactive']);
    expect(targets(provider('Maintenance'))).toEqual(['Active', 'Inactive']);
    expect(targets(provider('Error'))).toEqual(['Active', 'Inactive']);
  });

  it('blocks activation of unconfigured or unsupported providers', () => {
    const activate = (p: ProviderIntegrationDto) => availabilityActions(p).find(a => a.target === 'Active')!;
    expect(activate(provider('Inactive')).blockedReason).toBeNull();
    expect(activate(provider('Inactive', { isConfigured: false })).blockedReason).toContain('configured');
    expect(activate(provider('Inactive', { providerCode: 'PAYPAL' })).blockedReason).toContain('no adapter');
  });

  it('saves inactive providers directly and sends anything else to approval', () => {
    expect(configurationNeedsApproval(provider('Inactive'))).toBeFalse();
    for (const s of ['Active', 'Degraded', 'Maintenance', 'Error'] as IntegrationStatus[]) {
      expect(configurationNeedsApproval(provider(s))).withContext(s).toBeTrue();
    }
  });

  it('lists the four task capabilities first and marks missing ones as not set', () => {
    const rows = capabilityRows([
      { id: 'c1', providerIntegrationId: 'p1', capability: 'Refund', isEnabled: true },
      { id: 'c2', providerIntegrationId: 'p1', capability: 'Payout', isEnabled: false }
    ]);
    expect(rows.filter(r => r.core).map(r => r.capability)).toEqual(['Payment', 'Refund', 'Payout', 'PaymentStatusQuery']);
    expect(rows.find(r => r.capability === 'Refund')!.enabled).toBeTrue();
    expect(rows.find(r => r.capability === 'Payout')!.enabled).toBeFalse();
    expect(rows.find(r => r.capability === 'Payment')!.enabled).toBeNull();
  });

  it('requires an absolute http(s) base URL', () => {
    expect(isAbsoluteUrl('https://api.provider.example')).toBeTrue();
    expect(isAbsoluteUrl('http://10.0.0.1:8080/v1')).toBeTrue();
    expect(isAbsoluteUrl('api.provider.example')).toBeFalse();
    expect(isAbsoluteUrl('ftp://files.example')).toBeFalse();
  });
});

describe('ProvidersService', () => {
  let service: ProvidersService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ProvidersService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('raises availability changes as approvals whose proposal matches Payment\'s request', () => {
    service.requestAvailability(provider('Active'), 'Inactive', 'Provider outage').subscribe();
    const req = http.expectOne(r => r.url.endsWith('api/v1/admin/approvals'));
    expect(req.request.method).toBe('POST');
    expect(req.request.body.actionType).toBe('provider.availability.change');
    expect(req.request.body.targetModule).toBe('payment');
    expect(req.request.body.targetEntityId).toBe('p1');
    expect(JSON.parse(req.request.body.proposalJson)).toEqual({
      status: 'Inactive', reason: 'Provider outage', idempotencyKey: null, approvalReference: null
    });
    req.flush({ success: true, data: {} });
  });

  it('raises live configuration changes as provider.config.live_change approvals', () => {
    service.requestLiveConfiguration(provider('Active'), { baseUrl: 'https://new.example', isConfigured: null }, 'Move host').subscribe();
    const req = http.expectOne(r => r.url.endsWith('api/v1/admin/approvals'));
    expect(req.request.body.actionType).toBe('provider.config.live_change');
    expect(JSON.parse(req.request.body.proposalJson)).toEqual({
      baseUrl: 'https://new.example', metadataJson: null, isConfigured: null, idempotencyKey: null, approvalReference: null
    });
    req.flush({ success: true, data: {} });
  });

  it('saves inactive provider configuration directly on Payment', () => {
    service.configure('p1', { baseUrl: null, isConfigured: true }).subscribe();
    const req = http.expectOne(r => r.url.endsWith('api/v1/admin/providers/p1/configuration'));
    expect(req.request.method).toBe('POST');
    expect(req.request.body.isConfigured).toBeTrue();
    expect(req.request.body.baseUrl).toBeNull();
    req.flush({ success: true, data: {} });
  });
});
