// Mewgenics 1.1.21239 x64, pilout loader v1.4.0
#include <windows.h>
#include <wincrypt.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <stdarg.h>
#include "disorders.h"
typedef uintptr_t P;
typedef long long ID;
typedef struct { P seed; int part[15]; char status[2][96]; } Profile;
typedef struct { ID id; P entity,cat; Profile p; int inside; } Cat;
#define MAXC 512
static Cat old[MAXC],now[MAXC],queue[MAXC];
static Profile born[MAXC];
static int no,nn,nb,nq;
static const char *groups[]={"body","head","tail","legs","legs","legs","legs","eyes","eyes","eyebrows","eyebrows","ears","ears","mouth","texture"};
static const char *digits[]={"01234","0123456","0134","01234567","01234567","01234567","01234567","01456","01456","012","012","01234","01234","0134","0123456"};
static int defect(int i,int v){
 return v==-2 || (v>=700 && v<=707 && strchr(digits[i],'0'+v-700)!=NULL);
}
static int known(const char *s){
 if(!strcmp(s,"None"))return 1;
 for(int i=0;diseases[i];i++)if(!strcmp(s,diseases[i]))return 1;
 return 0;
}
static int decide(Cat *x,char *why){
 Profile *p=&x->p;
 strcpy(why,"保留：身份或状态不确定");
 if(!x->inside || x->id<=0 || !p->seed)return 0;
 for(int i=0;i<no;i++)if(old[i].id==x->id || old[i].p.seed==p->seed)return 0;
 int hits=0;
 for(int i=0;i<nn;i++)if(now[i].id==x->id || now[i].p.seed==p->seed)hits++;
 if(hits!=1)return 0;
 hits=0;
 for(int i=0;i<nb;i++)if(born[i].seed==p->seed){
  if(memcmp(p,&born[i],sizeof *p))return 0;
  hits++;
 }
 if(hits!=1 || !known(p->status[0]) || !known(p->status[1]))return 0;
 int d=-1;
 for(int i=0;i<15;i++){
  int v=p->part[i];
  if(v< -2 || v>9999)return 0;
  if(defect(i,v))d=i;
 }
 if(d<0 && !strcmp(p->status[0],"None") && !strcmp(p->status[1],"None")){
  strcpy(why,"保留：未命中");return 0;
 }
 sprintf(why,"候选：缺陷=%s(%d) 疾病=%s/%s",d<0?"无":groups[d],d<0?0:p->part[d],p->status[0],p->status[1]);
 return 1;
}
static int same(Cat *x,Cat *y){
 char why[512];
 return x->id==y->id && x->entity==y->entity && x->cat==y->cat &&
 !memcmp(&x->p,&y->p,sizeof x->p) && decide(y,why);
}
static int readmem(P addr,void *out,size_t n){
 SIZE_T got=0;
 return addr>=65536 && ReadProcessMemory(GetCurrentProcess(),(void*)addr,out,n,&got)&&got==n;
}
static inline P ptr(P a){P v=0;return readmem(a,&v,8)?v:0;}
static int profile(P c,Profile *p){
 unsigned char b[0xc58];
 memset(p,0,sizeof *p);
 if(!readmem(c,b,sizeof b))return 0;
 memcpy(&p->seed,b,8);
 for(int i=0;i<14;i++)memcpy(p->part+i,b+0x90+84*i,4);
 memcpy(p->part+14,b+0x78,4);
 for(int i=0;i<2;i++){
  unsigned char *s=b+0x960+40*i;
  P len,cap,heap;
  memcpy(&len,s+16,8);memcpy(&cap,s+24,8);memcpy(&heap,s,8);
  if(!len || len>=96 || cap<len || cap<15 || cap>4096)return 0;
  if(!readmem(cap==15?(P)s:heap,p->status[i],len+1) || strlen(p->status[i])!=len)return 0;
 }
 return 1;
}
typedef struct {unsigned version;P base;void (*log)(const char*);void *(*hook)(P,void*);void *unhook;void (*sub)(int,void*);} Api;
#ifndef TEST
static P base;
static void (*breed)(P,P,P,double,P);
#endif
static P scene,house;
static int recording,pending,frames,armed;
static DWORD owner;
 #ifndef TEST
static int logline(const char *fmt,...){
 FILE *f=fopen("E:\\miew\\preview.txt","ab");if(!f)return 0;
 SYSTEMTIME t;GetLocalTime(&t);
 fprintf(f,"%04d-%02d-%02d %02d:%02d:%02d  ",t.wYear,t.wMonth,t.wDay,t.wHour,t.wMinute,t.wSecond);
 va_list a;va_start(a,fmt);vfprintf(f,fmt,a);va_end(a);fputs("\r\n",f);
 int ok=!ferror(f);return fclose(f)==0 && ok;
}
static int enabled(void){
 FILE *f=fopen("E:\\miew\\AUTO","rb");if(!f)return 0;
 char b[64]={0};fgets(b,sizeof b,f);fclose(f);char expected[64];FILETIME t,e,k,u;
 if(!GetProcessTimes(GetCurrentProcess(),&t,&e,&k,&u))return 0;
 sprintf(expected,"AUTO-%lu-%lu-%lu",GetCurrentProcessId(),t.dwHighDateTime,t.dwLowDateTime);
 return !strcmp(b,expected);
}
static P findhouse(void){
 P md=ptr(base+0x13dac30),dir=ptr(md+40),a=ptr(dir),z=ptr(dir+8),found=0;
 if(!a||z<a||z-a>8192)return 0;
 for(;a<z;a+=8){
  P s=ptr(a);char name[6];
  if(s && ptr(s+0x4b8+16)==5 && readmem(s+0x4b8,name,6)&&!memcmp(name,"House",6)){
   if(found)return 0;
   found=s;
  }
 }
 return found;
}
static int scan(Cat *out){
 P s=findhouse(),v=ptr(s+24),data=ptr(v+8),db=ptr(ptr(base+0x13dac30)+1432);
 unsigned n;BYTE busy;int count=0;
 if(!s||s!=scene||!db||!data||!readmem(s+0x4b0,&busy,1)||busy||!readmem(v+4,&n,4)||n>100000)return -1;
 for(unsigned i=0;i<n;i++){
  P e,vt;if(!readmem(data+i*8,&e,8))return -1;
  if(!e)continue;
  if(!readmem(e,&vt,8))return -1;
  if(vt!=base+0xefd038)continue;
  if(count>=MAXC)return -1;
  Cat *x=&out[count++];memset(x,0,sizeof *x);
  x->entity=e;x->id=(ID)ptr(e+128);
  if(x->id<=0)return -1;
  x->cat=((P(*)(P,ID))(base+0xd7220))(db,x->id);
  if(!x->cat || ptr(x->cat+0xc48)!=(P)x->id)return -1;
  x->p.seed=ptr(x->cat);
  if(!x->p.seed)return -1;
  BYTE active;
  if(ptr(e+0xe8)&&readmem(e+0x88,&active,1)&&active &&
   ((BYTE(*)(P))(base+0x1fe910))(e) && profile(x->cat,&x->p))x->inside=1;
 }
 return count;
}
static void removeOne(P e){((void(*)(P))(base+0x1ff2e0))(e);}
#else
static int mode,removed,stopFirst,sourceCount;
static Cat source[12];
static int enabled(void){return mode;}
static int logline(const char *fmt,...){return fmt!=NULL;}
static P findhouse(void){return 10;}
static int scan(Cat *out){memcpy(out,source,sourceCount*sizeof(Cat));return sourceCount;}
static void removeOne(P e){
 if(e!=31 && e!=32)abort();
 removed++;if(stopFirst)mode=0;
}
#endif
#ifndef TEST
static void observe(P k,P a,P b,double coef,P furniture){
 breed(k,a,b,coef,furniture);
 if(!recording||owner!=GetCurrentThreadId())return;
 if(nb>=MAXC || ptr(k+0xc48)!=(P)-1 || !profile(k,&born[nb])){recording=0;logline("取消：出生字段异常");return;}
 nb++;
}
#endif
static void before(P *arg){
 pending=recording=nb=nq=0;owner=GetCurrentThreadId();house=*arg;
 scene=findhouse();no=scan(old);armed=enabled();
 if(logline("夜晚开始 模式=%s 原有数量=%d",armed?"实验自动":"预览",no)&&no>0)recording=1;
}
static void after(P *arg){
 pending=recording&&owner==GetCurrentThreadId()&&*arg==house&&nb>0;
 recording=frames=0;logline("出生记录=%d 等待核对=%d",nb,pending);
}
static void update(P *arg){
 if(!pending)return;
 if(*arg!=house||owner!=GetCurrentThreadId()){pending=0;logline("取消：场景改变");return;}
 if(armed&&!enabled())armed=0;
 if(++frames<30)return;
 pending=0;
 nn=scan(now);
 if(nn<=0){logline("取消：无法读取房屋");return;}
 int ok=1;
 for(int i=0;i<nn;i++){
  Cat *x=&now[i];int prior=0;
  for(int j=0;j<no;j++)if(old[j].id==x->id)prior=1;
  if(prior)continue;
  char reason[512];if(decide(x,reason))queue[nq++]=*x;
  ok&=logline("ID=%lld %s",x->id,reason);
 }
 if(!logline("核对结束 候选=%d 出生=%d",nq,nb)||!ok||!armed)return;
 for(int i=0;i<nq && enabled();i++){
  nn=scan(now);if(nn<=0)return;
  for(int j=0;j<nn;j++)if(same(&queue[i],&now[j])){
   if(!logline("请求移除 ID=%lld",now[j].id)||!enabled())return;
   removeOne(now[j].entity);
   break;
  }
 }
}
#ifndef TEST
static int compatible(void){
 WCHAR path[MAX_PATH];if(GetModuleFileNameW(NULL,path,MAX_PATH)>=MAX_PATH)return 0;
 FILE *f=_wfopen(path,L"rb");if(!f)return 0;
 HCRYPTPROV provider=0;HCRYPTHASH hash=0;BYTE buf[32768],digest[32];DWORD len=32;size_t n;
 int ok=CryptAcquireContextW(&provider,NULL,NULL,PROV_RSA_AES,CRYPT_VERIFYCONTEXT)&&CryptCreateHash(provider,CALG_SHA_256,0,0,&hash);
 while(ok&&(n=fread(buf,1,sizeof buf,f)))ok=CryptHashData(hash,buf,(DWORD)n,0);
 ok=ok&&!ferror(f)&&CryptGetHashParam(hash,HP_HASHVAL,digest,&len,0);
 fclose(f);if(hash)CryptDestroyHash(hash);if(provider)CryptReleaseContext(provider,0);
 if(!ok)return 0;
 char hex[65];for(int i=0;i<32;i++)sprintf(hex+2*i,"%02x",digest[i]);
 return !strcmp(hex,"4127cd6a792ae528bca6f65a8873dd61789591937d87656c2b586a5e30eb77ea");
}
// Unique call site from the public UnnaturalSelection breeding signature.
static P breedingRva(void){
 const int pattern[]={0x48,0x8b,0xcb,0xe8,-1,-1,-1,-1,0x48,0x8b,0xf8,0x48,0x8b,0xd6,0x49,0x8b,0xcd,0xe8,-1,-1,-1,-1,0x48,0x8b,0xd8,0x48,0x8b,0xd5,0x49,0x8b,0xcd,0xe8,-1,-1,-1,-1,0x4c,0x89,0x74,0x24,0x20,0x0f,0x28,0xde,0x4c,0x8b,0xc3,0x48,0x8b,0xd0,0x48,0x8b,0xcf,0xe8};
 IMAGE_NT_HEADERS *h=(void*)(base+((IMAGE_DOS_HEADER*)base)->e_lfanew);
 IMAGE_SECTION_HEADER *s=IMAGE_FIRST_SECTION(h);P target=0;
 for(int i=0;i<h->FileHeader.NumberOfSections;i++,s++){
  if(memcmp(s->Name,".text",6))continue;
  BYTE *start=(BYTE*)(base+s->VirtualAddress),*end=start+s->Misc.VirtualSize;
  for(BYTE *b=start;b+58<=end;b++){
   if(*b!=0x48)continue;
   int j=0;for(;j<54;j++)if(pattern[j]>=0&&pattern[j]!=b[j])break;
   if(j==54){
    int rel;memcpy(&rel,b+54,4);P fn=(P)b+58+rel;
    if(target||fn<(P)start||fn>=(P)end)return 0;
    target=fn-base;
   }
  }
 }
 return target;
}
__declspec(dllexport) void MewMod_Init(Api *api){
 if(!api||api->version!=2||!compatible()){logline("版本不匹配，已停用");return;}
 base=api->base;P rva=breedingRva();
 if(!rva||!(breed=api->hook(rva,observe))){logline("出生事件不可用，已停用");return;}
 api->sub(26,before);api->sub(27,after);api->sub(6,update);
 logline("插件已加载，等待过夜");
}
#else
#include <assert.h>
static int tests;
static void check(const char *label,int expected){
 char why[512];int result=decide(now,why);
 printf("%s  %s\n",label,why);assert(result==expected);tests++;
}
// Offline records have no observed breed event. Even real status matches must stay.
static int replay(void){
 int total=0,existing;long long id;
 while(scanf("%lld %d",&id,&existing)==2){
  no=existing;nn=1;nb=0;
  now[0]=(Cat){id,1,1,{.seed=(P)id},1};
  old[0]=now[0];
  for(int i=0;i<14;i++)if(scanf("%d",&now[0].p.part[i])!=1)return 2;
  if(scanf("%95s %95s",now[0].p.status[0],now[0].p.status[1])!=2)return 2;
  char why[512];
  if(decide(now,why))return 3;
  // Stress the old-ID guard even if the birth signal is erroneously replayed.
  if(existing){
   nb=1;strcpy(now[0].p.status[0],"Pox");born[0]=now[0].p;
   if(decide(now,why))return 4;
  }
  total++;
 }
 printf("%d",total);return total?0:1;
}
int main(int argc,char **argv){
 if(argc==2 && !strcmp(argv[1],"--replay"))return replay();
 unsigned char raw[0xc58]={0};raw[0]=55;
 for(int i=0;i<2;i++){unsigned char *s=raw+0x960+40*i;memcpy(s,"None",5);s[16]=4;s[24]=15;}
 Profile p;assert(profile((P)raw,&p));
 raw[0x970]=99;assert(!profile((P)raw,&p));raw[0x970]=4;
 assert(profile((P)raw,&p));nn=nb=no=1;old[0].id=1;
 now[0]=(Cat){2,3,4,p,1};born[0]=p;
 check("健康",0);p.part[13]=1500;p.part[7]=702;born[0]=now[0].p=p;check("普通性状",0);
 strcpy(p.status[1],"Pox");born[0]=now[0].p=p;check("仅疾病",1);
 p.part[3]=703;born[0]=now[0].p=p;check("同时命中",1);
 strcpy(p.status[1],"None");born[0]=now[0].p=p;check("仅缺陷",1);
 old[0].id=2;check("旧猫",0);old[0].id=1;
 nb=0;check("无出生记录",0);nb=2;born[1]=p;check("重复出生",0);nb=1;
 nn=2;now[1]=now[0];check("重复身份",0);nn=1;
 now[0].inside=0;check("屋外",0);now[0].inside=1;
 queue[0]=now[0];assert(same(queue,now));now[0].entity++;assert(!same(queue,now));
 now[0].p.part[2]=700;check("状态变化",0);
 strcpy(p.status[0],"Unknown");born[0]=now[0].p=p;check("未知疾病槽",0);
 assert(defect(13,-2)&&!defect(13,702)&&!defect(7,703)&&defect(7,706));
 P h=10;
 for(int run=0;run<5;run++){
  mode=run!=0;removed=0;stopFirst=run==2;
  sourceCount=1;source[0]=(Cat){1,30,4,{.seed=100},1};before(&h);
  for(int i=1;i<=4;i++){
   Profile q={.seed=100+i};strcpy(q.status[0],i==2?"None":"Pox");strcpy(q.status[1],"None");
   if(i==2)q.part[3]=703;
   if(i==3)strcpy(q.status[0],"None");
   source[i]=(Cat){i+1,30+i,50+i,q,1};
   if(i<4)born[nb++]=q;
  }
  sourceCount=5;after(&h);
  if(run==3)mode=0;
  if(run==4)h++;
  for(int i=0;i<90;i++)update(&h);
  assert(removed==(run==1?2:run==2?1:0));
  printf("batch %d mock removals %d OK\n",run,removed);
 }
 printf("PASS %d cases + field & identity checks\n",tests);
}
#endif

