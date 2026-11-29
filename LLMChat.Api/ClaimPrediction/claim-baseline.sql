DECLARE @OrganizationId INT = 1;
DECLARE @FacilityId INT = 1;
DECLARE @EncounterNo INT = 0;
SELECT c.OrganizationID,c.FacilityID,c.ClaimID,c.ClaimIdentifier,c.EncounterNo,c.EpisodeId,
c.EncounterType,c.EncounterDateTime,c.EncounterEndTime,c.DischargeDateTime,c.AdmissionSpecialty,
c.ClaimType,c.Status AS ClaimStatus,c.SubmissionType,c.InvoiceDate,c.SubmittedOn,c.ResponseReceivedOn,
c.CreatedOn AS ClaimCreatedOn,c.ModifiedOn AS ClaimModifiedOn,
c.GrossAmount,c.NetAmount,c.DiscountAmount,c.PatientShare,c.CompanyShare,c.PatientTax,c.CompanyTax,
c.PayerID,payer.PayerName,c.PayerPolicyId,policy.PayerPolicyName,policy.PayerPolicyExpiryDate,
c.PolicyClassName,c.IsInsuranceEligible,c.EligibilityCode,c.PreAuthNo,
f.FacilityName,cl.ClinicID,cl.ClinicName,doc.DoctorID,doc.DoctorName,
CASE WHEN p.PatientDOB IS NULL OR c.EncounterDateTime IS NULL OR CAST(p.PatientDOB AS date)>CAST(c.EncounterDateTime AS date) THEN NULL ELSE DATEDIFF(YEAR,CAST(p.PatientDOB AS date),CAST(c.EncounterDateTime AS date))-CASE WHEN DATEADD(YEAR,DATEDIFF(YEAR,CAST(p.PatientDOB AS date),CAST(c.EncounterDateTime AS date)),CAST(p.PatientDOB AS date))>CAST(c.EncounterDateTime AS date) THEN 1 ELSE 0 END END AS PatientAgeAtEncounter,
p.PatientGender,p.VisitType,
v.VitalSignCreatedOn,v.BloodPressure,v.Pulse,v.Temperature,v.Respiration,v.RespiratoryRate,v.OxygenSaturation,v.Height,v.Weight,v.BodyMassIndex,v.BirthWeight,v.AdmissionWeight,
v.MainSymptoms,v.SignificantSigns,v.HistoryOfPresentIllness,v.PatientHistory,v.PhysicalExamination,v.PhysicianNotesConditions,v.InvestigationResult,v.TreatmentPlan,
JSON_QUERY((SELECT doctorSpecialty.ExternalCode,doctorSpecialty.IsActive FROM dbo.RCM_DoctorSpecialities AS doctorSpecialty WHERE doctorSpecialty.OrganizationID=doc.OrganizationID AND doctorSpecialty.FacilityID=doc.FacilityID AND doctorSpecialty.FacilityGroupID=doc.FacilityGroupID AND doctorSpecialty.DoctorID=doc.DoctorID FOR JSON PATH,INCLUDE_NULL_VALUES)) AS DoctorSpecialties,
JSON_QUERY((SELECT diagnosis.LineitemNo,diagnosis.DiagnosisCode,diagnosis.DiagnosisDescription,diagnosis.DiagnosisType,diagnosis.DiagnosisCodeType,diagnosis.IllnessTypeIndicator,diagnosis.ConditionOnset,diagnosis.MorphologyCode,diagnosis.IsActive,diagnosis.ISDischarge AS IsDischarge FROM dbo.RCM_ClaimDiagnosis AS diagnosis WHERE diagnosis.OrganizationID=c.OrganizationID AND diagnosis.ClaimID=c.ClaimID FOR JSON PATH,INCLUDE_NULL_VALUES)) AS Diagnoses,
JSON_QUERY((SELECT service.LineitemNo,service.ServiceID,service.ServiceCode,service.StandardCode,service.StandardCode2,service.NphiesCodeType,service.ServiceType,catalog.ServiceCatalogName,category.ServiceCategoryName,catalog.NphiesCodeSystem AS CatalogNphiesCodeSystem,service.ServiceQuantity,service.DaysSupplies,service.ServiceStartDateTime,service.ServiceEndDateTime,service.IsPerformed,service.IsDeleted,service.IsRefund,service.IsReturn,service.IsPackage,service.ParentServiceId,service.ServiceGrossAmount,service.ServiceNetAmount,service.ServiceDiscountAmount,service.ServicePatientShare,service.ServiceCompanyShare,service.PatientTax,service.CompanyTax,service.ApprovalNo,service.Status AS ServiceStatus,service.NphiesStatus,service.ReasonCode,
JSON_QUERY(COALESCE(NULLIF((SELECT DISTINCT reason.ParameterTypeNameN AS ReasonCode, reason.ParameterTypeName AS Reason
    FROM dbo.Rcm_ParameterType AS reason
    WHERE reason.ParameterGroup = 2 AND reason.ParameterTypeNameN = service.ReasonCode
    FOR JSON PATH, INCLUDE_NULL_VALUES), ''), '[]')) AS RejectionReasons,
service.ItemReason,service.Remarks,service.ObservationRemarks,JSON_QUERY((SELECT observation.LineItemNo,observation.Type,observation.Code,observation.Value,observation.Valuetype,observation.Status,observation.IsActive,observation.isDenialResponse,observation.CreatedOn,observation.ModifiedOn FROM dbo.RCM_ClaimServices_Detail_Observation AS observation WHERE observation.OrganizationID=service.OrganizationID AND observation.ClaimID=service.ClaimID AND observation.ServiceID=service.ServiceID AND observation.ServiceLineitemNo=service.LineitemNo FOR JSON PATH,INCLUDE_NULL_VALUES)) AS Observations FROM dbo.RCM_ClaimServicesDetail AS service LEFT JOIN dbo.RCM_ServiceCatalog AS catalog ON catalog.OrganizationID=service.OrganizationID AND catalog.ServiceID=service.ServiceID LEFT JOIN dbo.RCM_ServiceCategory AS category ON category.OrganizationID=catalog.OrganizationID AND category.FacilityGroupID=catalog.FacilityGroupID AND category.ServiceCategoryID=catalog.ServiceCategoryID WHERE service.OrganizationID=c.OrganizationID AND service.ClaimID=c.ClaimID FOR JSON PATH,INCLUDE_NULL_VALUES)) AS ClaimServices
FROM dbo.RCM_Claim AS c with(nolock)
LEFT JOIN dbo.RCM_ClaimPatientDetail AS p with(nolock) ON p.OrganizationID=c.OrganizationID AND p.ClaimID=c.ClaimID
LEFT JOIN dbo.RCM_ClaimVitalSigns AS v with(nolock) ON v.OrganizationID=c.OrganizationID AND v.ClaimID=c.ClaimID
LEFT JOIN dbo.RCM_Facility AS f with(nolock) ON f.OrganizationID=c.OrganizationID AND f.FacilityID=c.FacilityID
LEFT JOIN dbo.RCM_Clinic AS cl with(nolock) ON cl.OrganizationID=c.OrganizationID AND cl.FacilityID=c.FacilityID AND cl.FacilityGroupID=f.FacilityGroupID AND cl.ClinicID=c.ClinicID
LEFT JOIN dbo.RCM_Doctor AS doc with(nolock) ON doc.OrganizationID=c.OrganizationID AND doc.FacilityID=c.FacilityID AND doc.FacilityGroupID=f.FacilityGroupID AND doc.DoctorID=c.DoctorID
LEFT JOIN dbo.RCM_Payer AS payer with(nolock) ON payer.OrganizationID=c.OrganizationID AND payer.PayerID=c.PayerID
LEFT JOIN dbo.RCM_PayerPolicy AS policy with(nolock) ON policy.OrganizationID=c.OrganizationID AND policy.PayerID=c.PayerID AND policy.PayerPolicyID=c.PayerPolicyId
WHERE c.OrganizationID=@OrganizationId AND c.FacilityID=@FacilityId AND (@EncounterNo=0 OR c.EncounterNo=@EncounterNo)
AND c.InvoiceDate>=@InvoiceDateFrom AND c.InvoiceDate<DATEADD(DAY,1,@InvoiceDateTo)
AND c.status IN (71,9) AND c.encountertype=1
ORDER BY c.InvoiceDate,c.EncounterNo,c.ClaimID
OPTION (RECOMPILE);
