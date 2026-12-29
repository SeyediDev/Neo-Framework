const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
const root=path.join(__dirname,'../src/Fanasa.AccessManagement.Web');

test('navigation puts the unified IGA workspace first, keeps specialist routes, filters admin links, and marks exact active page',()=>{
  const layout=fs.readFileSync(path.join(root,'Pages/Shared/_Layout.cshtml'),'utf8');
  const routes=['Identity','Organization','Governance','Audit','Products','Platform','Centers','Tenancy','Billing','Accounting','Architecture','OrganizationHr','UsageAccounting'];
  for(const route of routes)assert.ok(layout.includes(`Page: "/${route}"`),route);
  assert.ok(layout.indexOf('Page: "/Identity"')>0 && layout.indexOf('Page: "/Identity"')<layout.indexOf('Page: "/Organization"'));
  assert.match(layout,/Where\(link => !link.Admin \|\| admin\)/);
  assert.match(layout,/link.Page == currentPage \? "page" : null/);
  for(const route of ['OrganizationHr','UsageAccounting'])assert.match(layout,new RegExp(`Page: "/${route}", Label: "[^"]+", Admin: true`));
  for(const legacy of ['Tenants','Users','Roles'])assert.ok(!layout.includes(`Page: "/${legacy}"`),`legacy placeholder route ${legacy} should not remain in primary navigation`);
});
test('legacy placeholder pages redirect into the unified IGA tabs',()=>{
  const expectations={ 'Users.cshtml':'tab=people', 'Roles.cshtml':'tab=apps', 'Tenants.cshtml':'tab=org', 'Index.cshtml':'/Identity' };
  for(const [file,needle] of Object.entries(expectations)){
    const page=fs.readFileSync(path.join(root,'Pages',file),'utf8');
    assert.ok(page.includes(needle),`${file} should redirect to ${needle}`);
  }
});
test('brand shell stylesheet and IGA page are wired into the layout',()=>{
  const layout=fs.readFileSync(path.join(root,'Pages/Shared/_Layout.cshtml'),'utf8');
  assert.ok(layout.includes('brand-refresh.css'));
  const identity=fs.readFileSync(path.join(root,'Pages/Identity.cshtml'),'utf8');
  for(const marker of ['iga-app','identity.css','identity.js','role="tablist"','data-tab="people"','data-tab="apps"','data-tab="org"','data-tab="access"','data-tab="plane"','data-tab="evidence"'])assert.ok(identity.includes(marker),marker);
});
test('mobile disclosure initially closes, desktop opens, resize restores accessibility',()=>{
  for(const mobile of [true,false]){
    const menu={open:true};let change;
    const media={matches:mobile,addEventListener(event,listener){assert.equal(event,'change');change=listener}};
    vm.runInNewContext(fs.readFileSync(path.join(root,'wwwroot/js/platform-navigation.js'),'utf8'),{document:{querySelector:()=>menu},window:{matchMedia:()=>media}});
    assert.equal(menu.open,!mobile);
    media.matches=!mobile;change();assert.equal(menu.open,mobile);
  }
});
test('architecture exposes dated delivery boundaries and the real developer roadmap route',()=>{
  const page=fs.readFileSync(path.join(root,'Pages/Architecture.cshtml'),'utf8');
  for(const phrase of ['۲۳ اکتبر ۲۰۲۶','CI/CD خودکار هنوز پذیرش نهایی نشده','localhost فقط محیط موقت','نه پایش زنده','مدیریت قراردادها با GitLab CI','NeoAgA با Jenkins','view=roadmap'])assert.ok(page.includes(phrase),phrase);
  for(const gate of ['G1','G2','G3','G4'])assert.ok(page.includes(gate));
});
