import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ClinicalRecordsApiService } from './clinical-records-api.service';

describe('ClinicalRecordsApiService odontogram history', () => {
  let service: ClinicalRecordsApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ClinicalRecordsApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests the clinical condition history from the existing endpoint', () => {
    service.getOdontogramHistory('patient/1').subscribe(events => expect(events).toEqual([]));
    const request = http.expectOne('/api/patients/patient%2F1/medical-record/odontogram/history');
    expect(request.request.method).toBe('GET');
    request.flush([]);
  });
});
