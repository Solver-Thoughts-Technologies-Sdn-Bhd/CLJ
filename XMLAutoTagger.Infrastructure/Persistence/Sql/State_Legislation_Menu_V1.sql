-- Run after State_Legislation_Tables_V1.sql in an initialized XMLTagger installation.
-- Only register new menu entries. Preserve existing overrides and role permissions.
BEGIN;
INSERT INTO user_mgmt.menu_groups(menu_group_id,group_code,group_name,group_order)
SELECT gen_random_uuid(),'state_legislation','State Legislation',32
WHERE NOT EXISTS (SELECT 1 FROM user_mgmt.menu_groups WHERE lower(group_name)='state legislation')
ON CONFLICT (group_code) DO NOTHING;

WITH desired(code,label,icon,route,ordering) AS (
    VALUES ('state_tagger','State Legislation Tagger','ti-file-code','/StateLegislation',10),
           ('state_records','State Records','ti-database','/StateLegislation/Records',20)
), added AS (
    INSERT INTO user_mgmt.screens
        (screen_id,screen_code,screen_name,screen_group,group_order,icon_name,
         route_path,sort_order,is_active,created_at,updated_at)
    SELECT gen_random_uuid(),code,label,'State Legislation',32,icon,route,ordering,true,now(),now()
    FROM desired d WHERE NOT EXISTS (
        SELECT 1 FROM user_mgmt.screens s WHERE lower(s.screen_code)=d.code
    )
    ON CONFLICT DO NOTHING RETURNING screen_id
)
INSERT INTO user_mgmt.role_screen_permissions
    (rsp_id,role_id,screen_id,perm_level,created_at,updated_at)
SELECT gen_random_uuid(),r.role_id,a.screen_id,
    CASE WHEN r.role_code='admin' THEN 'admin'
         WHEN r.role_code IN ('editor','senior_editor') THEN 'edit'
         ELSE 'view' END,now(),now()
FROM added a CROSS JOIN user_mgmt.roles r;
COMMIT;
