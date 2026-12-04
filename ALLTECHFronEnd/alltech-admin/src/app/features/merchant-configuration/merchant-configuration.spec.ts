import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { MerchantConfiguration } from './merchant-configuration';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';

describe('MerchantConfiguration - Document Type Form Validation', () => {
  let fixture: ComponentFixture<MerchantConfiguration>;
  let component: MerchantConfiguration;
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    const authStub = {
      hasPermission: () => true
    };

    const toastStub = {
      success: jasmine.createSpy('success'),
      error: jasmine.createSpy('error')
    };

    await TestBed.configureTestingModule({
      imports: [MerchantConfiguration],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: authStub },
        { provide: ToastService, useValue: toastStub },
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              queryParamMap: {
                get: (key: string) => (key === 'category' ? 'document-types' : null)
              }
            }
          }
        }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(MerchantConfiguration);
    component = fixture.componentInstance;
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    // Flush or ignore pending requests from ngOnInit
    const pending = httpMock.match(() => true);
    for (const req of pending) {
      req.flush({ data: [] });
    }
    httpMock.verify();
  });

  it('initializes openCreateDocType with empty fields and clean error states', () => {
    component.openCreateDocType();

    expect(component.docModalOpen()).toBeTrue();
    expect(component.editingDocType()).toBeNull();
    expect(component.docFormErrors()).toEqual({});
    expect(component.docModalError()).toBeNull();

    const form = component.docForm();
    expect(form.name).toBe('');
    expect(form.module).toBe('');
    expect(form.documentCategory).toBe('');
    expect(form.allowedExtensions).toEqual([]);
    expect(form.maxFileSizeMb).toBe('');
    expect(form.isActive).toBeTrue();
    expect(form.isRequired).toBeTrue();
  });

  it('displays validation errors for all empty required fields when validateDocForm is called', () => {
    component.openCreateDocType();

    const isValid = component.validateDocForm();
    expect(isValid).toBeFalse();

    const errors = component.docFormErrors();
    expect(errors.name).toBe('Name is required');
    expect(errors.module).toBe('Module is required');
    expect(errors.documentCategory).toBe('Document category is required');
    expect(errors.maxFileSizeMb).toBe('Max file size is required');
    expect(errors.allowedExtensions).toBe('At least one file extension is required');
  });

  it('validates missing category and negative or zero file size', () => {
    component.openCreateDocType();
    component.docForm.set({
      name: 'Trade License',
      module: 'merchant',
      documentCategory: '',
      allowedExtensions: ['pdf'],
      maxFileSizeMb: '0',
      description: '',
      isActive: true,
      isRequired: true
    });

    const isValid = component.validateDocForm();
    expect(isValid).toBeFalse();

    const errors = component.docFormErrors();
    expect(errors.documentCategory).toBe('Document category is required');
    expect(errors.maxFileSizeMb).toBe('Max file size must be greater than 0 MB');
  });

  it('passes validation when all required fields have valid values', () => {
    component.openCreateDocType();
    component.docForm.set({
      name: 'Commercial Registration',
      module: 'merchant',
      documentCategory: 'KybVerification',
      allowedExtensions: ['pdf', 'jpg'],
      maxFileSizeMb: '10',
      description: 'Official Trade License',
      isActive: true,
      isRequired: true
    });

    const isValid = component.validateDocForm();
    expect(isValid).toBeTrue();
    expect(component.docFormErrors()).toEqual({});
  });

  it('clears individual field error when clearDocError is invoked', () => {
    component.openCreateDocType();
    component.validateDocForm();

    expect(component.docFormErrors().name).toBe('Name is required');

    component.clearDocError('name');
    expect(component.docFormErrors().name).toBeUndefined();
    expect(component.docFormErrors().module).toBe('Module is required');
  });

  it('does not send API request when form has validation errors', () => {
    component.openCreateDocType();
    component.submitDocModal();

    expect(component.docFormErrors().name).toBe('Name is required');
    // Verify no POST request was emitted
    httpMock.expectNone('/api/v1/document-types');
  });

  it('maps backend HTTP 400 document_type.name_exists to name field error', () => {
    component.openCreateDocType();
    component.docForm.set({
      name: 'Commercial Registration',
      module: 'merchant',
      documentCategory: 'KybVerification',
      allowedExtensions: ['pdf'],
      maxFileSizeMb: '10',
      description: '',
      isActive: true,
      isRequired: true
    });

    component.submitDocModal();

    const req = httpMock.expectOne('/api/v1/document-types');
    expect(req.request.method).toBe('POST');

    // Simulate backend 400 name exists error
    req.flush(
      { code: 'document_type.name_exists', message: "A document type named 'Commercial Registration' already exists." },
      { status: 400, statusText: 'Bad Request' }
    );

    expect(component.docFormErrors().name).toBe("A document type named 'Commercial Registration' already exists.");
    expect(component.docModalError()).toBeNull();
    expect(component.docModalOpen()).toBeTrue();
  });

  it('maps backend ValidationProblemDetails errors to form fields', () => {
    component.openCreateDocType();
    component.docForm.set({
      name: 'Tax Clearance',
      module: 'merchant',
      documentCategory: 'KybVerification',
      allowedExtensions: ['pdf'],
      maxFileSizeMb: '10',
      description: '',
      isActive: true,
      isRequired: true
    });

    component.submitDocModal();

    const req = httpMock.expectOne('/api/v1/document-types');
    req.flush(
      {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          Name: ['Name cannot exceed 150 characters.'],
          MaxFileSizeBytes: ['Max file size must be greater than 0.']
        }
      },
      { status: 400, statusText: 'Bad Request' }
    );

    expect(component.docFormErrors().name).toBe('Name cannot exceed 150 characters.');
    expect(component.docFormErrors().maxFileSizeMb).toBe('Max file size must be greater than 0.');
    expect(component.docModalError()).toBeNull();
  });
});
