-- Run after installation in an isolated test database only.
-- Rolls back test records. Identity sequences can advance.
BEGIN;
DO $test$
DECLARE
  i int; v bigint; b bigint; who uuid:=gen_random_uuid();
  n text:='e-JT 987/2099';
BEGIN
  INSERT INTO ejt.issues(issue_date,year,issue_no,issue_name,note,status)
  VALUES ('2099-01-03',2099,n,'Synthetic issue','Test note','New') RETURNING id,revision INTO i,v;
  BEGIN
    INSERT INTO ejt.issues(issue_date,year,issue_no,issue_name,note) VALUES ('2099-01-03',2099,n,'Duplicate','Test');
    RAISE EXCEPTION 'Duplicate accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM ejt.workflow(i,v,'submit');
    RAISE EXCEPTION 'Unextracted submission accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    INSERT INTO ejt.email_blasts(issue_id,request_key,subject,body_html) VALUES(i,gen_random_uuid(),'Test','Body');
    RAISE EXCEPTION 'Draft email accepted';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM <> 'Only approved active issues can be distributed' THEN RAISE; END IF;
  END;
  v:=ejt.save_content(i,v,'{"title":"Case example","caseNumber":"XYZ_123","warnings":["Review date"],"subjectSections":["Civil"]}',
       who,'test.pdf',decode('25504446','hex'));
  IF NOT EXISTS (SELECT FROM ejt.issue_detail WHERE id=i AND template_css_class='jt-standard' AND has_pdf) THEN
    RAISE EXCEPTION 'Detail mapping failed';
  END IF;
  IF NOT EXISTS (SELECT FROM ejt.search_issues('Draft','xyz_123',2099) WHERE id=i) THEN
    RAISE EXCEPTION 'Search failed';
  END IF;
  v:=ejt.workflow(i,v,'submit',who);
  BEGIN
    UPDATE ejt.issues SET title='Changed', status='Approved' WHERE id=i;
    RAISE EXCEPTION 'Changed content during approval';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM <> 'Return to draft before editing' THEN RAISE; END IF;
  END;
  v:=ejt.workflow(i,v,'return',who,'Please revise');
  v:=ejt.save_content(i,v,'{"title":"Updated","templateId":"modern"}',who);
  v:=ejt.workflow(i,v,'submit',who);
  v:=ejt.workflow(i,v,'approve',who);
  IF NOT EXISTS (SELECT FROM ejt.email_ready WHERE id=i) OR
     (SELECT count(*) FROM ejt.issue_history WHERE issue_id=i)<>7 THEN RAISE EXCEPTION 'Approval/history failed'; END IF;
  BEGIN
    UPDATE ejt.issues SET title='Changed' WHERE id=i;
    RAISE EXCEPTION 'Approved edit accepted';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM <> 'Approved issue is locked' THEN RAISE; END IF;
  END;
  INSERT INTO ejt.email_blasts(issue_id,request_key,subject,body_html)
    VALUES(i,gen_random_uuid(),'Test','Body') RETURNING id INTO b;
  INSERT INTO ejt.email_deliveries(blast_id,recipient) VALUES(b,'test@example.invalid');
  INSERT INTO ejt.issues(issue_date,year,issue_no,issue_name,note)
    VALUES ('2099-01-03',2099,'e-JT 988/2099','Delete test','Test') RETURNING id,revision INTO i,v;
  v:=ejt.workflow(i,v,'delete',who);
  IF EXISTS (SELECT FROM ejt.issue_summary WHERE id=i) OR NOT EXISTS
    (SELECT FROM ejt.issue_history WHERE issue_id=i AND event='Deleted' AND actor_id=who)
    THEN RAISE EXCEPTION 'Soft delete failed'; END IF;
  RAISE NOTICE 'e-JT checks passed';
END $test$;
ROLLBACK;
