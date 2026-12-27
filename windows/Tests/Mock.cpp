// Simulated driver for the integration test only. No USB dependencies.
#include <cstdint>
#include <cstring>
#include <thread>
#include <chrono>
#include <atomic>
#include <vector>
#define API extern "C" __declspec(dllexport)
struct Transfer{void* device; uint8_t* data; int length,valid; void* rx; void* tx;};
struct Fake{
    bool open,started,amp;
    int rate,gain;
    uint64_t lo;
    void (*flush)(void*,int);
    void* context;
};
Fake a{},b{};
bool clockOn=false,armed=false;
int starts=0;
API int mock_starts(){return starts;}
const char* ids[]={"TEST-A","TEST-B"};
int board[]={0x6089,0x6089};
struct List{const char** serial; int* board; int* indexes; int count;};
List list{ids,board,nullptr,2};
API int mock_closed(){return !clockOn&&!armed&&!a.open&&!b.open&&!a.started&&!b.started&&!a.amp&&!b.amp;}
API int hackrf_init(){return mock_closed()?0:-3;}
API int hackrf_exit(){return mock_closed()?0:-1;}
API const char* hackrf_library_release(){return "VectorBench test fixture";}
API const char* hackrf_error_name(int){return "mock error";}
API List* hackrf_device_list(){return &list;}
API void hackrf_device_list_free(List*){}
API int hackrf_open_by_serial(const char* id, Fake** dev){
    if(std::strcmp(id,ids[0]) && std::strcmp(id,ids[1]))return -1;
    *dev=std::strcmp(id,ids[0])?&b:&a;
    if((*dev)->open)return -2;
    **dev={};(*dev)->open=true;
    return 0;
}
API int hackrf_close(Fake* d){d->open=false;return d->started?-1:0;}
API int hackrf_set_sample_rate(Fake* d,double rate){d->rate=static_cast<int>(rate);return 0;}
API int hackrf_set_freq(Fake* d,uint64_t f){d->lo=f;return 0;}
API int hackrf_set_amp_enable(Fake* d,uint8_t on){d->amp=on!=0;return 0;}
API int hackrf_set_antenna_enable(Fake*,uint8_t on){return on?-1:0;}
API int hackrf_set_clkout_enable(Fake* d,uint8_t on){clockOn=d==&a&&on;return 0;}
API int hackrf_get_clkin_status(Fake* d,uint8_t* seen){*seen=d==&b&&clockOn;return 0;}
API int hackrf_set_hw_sync_mode(Fake* d,uint8_t sync){
    if(sync && (!clockOn||d!=&b))return -1;
    if(d==&b)armed=sync!=0;
    return 0;
}
API int hackrf_set_txvga_gain(Fake* d,uint32_t g){d->gain=g;return 0;}
API int hackrf_enable_tx_flush(Fake* d,void (*flush)(void*,int),void* context){
    d->flush=flush;d->context=context;return 0;
}
API int hackrf_start_tx(Fake* d,int (*fill)(Transfer*),void* context){
    ++starts;
    if(clockOn && (!armed || (d==&a && !b.started)))return -2;
    if(!d->open||!d->flush||d->rate!=(d==&a||clockOn?8000000:10000000)||d->gain!=9||d->lo!=915000000||!d->amp)return -1;
    d->started=true;
    uint8_t data[4096];
    Transfer t{d,data,sizeof(data),0,nullptr,context};
    for(int i=0;i<64;i++){
        if(fill(&t)){d->flush(d->context,1);return 0;}
        if(t.valid<=0||t.valid>int(sizeof(data))||t.valid%2)return -3;
    }
    return 0;
}
API int hackrf_stop_tx(Fake* d){d->started=false;return 0;}
API int hackrf_is_streaming(Fake* d){return d->started?1:0;}
API int hackrf_set_lna_gain(Fake* d,uint32_t gain){d->gain=gain;return gain==16||gain==24?0:-1;}
static std::thread producer;
static std::atomic<bool> done;
API int hackrf_set_vga_gain(Fake*,uint32_t gain){return gain==12||gain==24?0:-1;}
API int hackrf_start_rx(Fake* d,int (*fill)(Transfer*),void* context){
    if(d->amp||!d->open||(clockOn&&d==&a&&!b.started))return -1;
    d->started=true;
    if(d->gain==24){
        done=false;
        producer=std::thread([=]{
            std::vector<uint8_t> buffer(262144);
            Transfer chunk{d,buffer.data(),262144,262144,context,nullptr};
            for(int i=0;!done&&i<160;i++){
                std::memset(buffer.data(),i,buffer.size());
                if(fill(&chunk))break;
                std::this_thread::sleep_for(std::chrono::milliseconds(8));
            }
        });
        return 0;
    }
    uint8_t bytes[]={128,127,0,64,255,32};
    Transfer t{d,bytes,6,6,context,nullptr};
    return fill(&t)||fill(&t);
}
API int hackrf_stop_rx(Fake* d){
    if(d->gain==24){done=true;if(producer.joinable())producer.join();}
    d->started=false;return 0;
}
API int hackrf_get_m0_state(Fake*,uint32_t* regs){regs[4]=7;return 0;}
