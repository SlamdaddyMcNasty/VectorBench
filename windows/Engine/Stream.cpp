#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <vector>

// libhackrf 2024.02.1 x64 callback ABI. The owner retains every table until close.
struct Transfer {
    void* device;
    uint8_t* buffer;
    int buffer_length, valid_length;
    void* rx_ctx;
    void* tx_ctx;
};
static_assert(sizeof(Transfer)==40);
struct Segment {
    std::vector<int8_t> bytes;
    uint64_t samples;
};
struct Stream {
    std::vector<Segment> items;
    size_t index=0;
    uint64_t at=0;
    int cycles;
    std::atomic<uint64_t> queued{0};
    std::atomic<int> state{0}; // feeding, awaiting flush, flushed, or failed
    std::atomic<bool> muted{false};
    std::vector<uint8_t> capture;
    uint64_t limit=0;
    std::atomic<uint64_t> consumed{0},lost{0};
    explicit Stream(int repeat) : cycles(repeat) {}
};

#define API extern "C" __declspec(dllexport)
API Stream* stream_new(int repeats) noexcept {
    if(repeats<0) return nullptr;
    try { return new Stream(repeats); } catch (...) {return nullptr;}
}
API void stream_delete(Stream* s) noexcept { delete s; }
API int capture_init(Stream* s,uint64_t count) noexcept {
    if(!s)return -1;
    s->limit=count;
    try{s->capture.resize(2ull*std::min<uint64_t>(count?count:8388608,8388608));return 0;}catch(...){return -1;}
}
API int capture_fill(Transfer* t) noexcept {
    if(!t||!t->rx_ctx)return -1;
    auto& s=*static_cast<Stream*>(t->rx_ctx);
    if(!t->buffer||t->valid_length<=0||t->valid_length>t->buffer_length||t->valid_length%2){
        s.state=-1;return -1;
    }
    // Single producer. Publish the write position after copying both sides of a wrap.
    if(s.state.load()!=0)return 0;
    auto write=s.queued.load(),capacity=s.capture.size()/2;
    uint64_t n=t->valid_length/2;
    if(s.limit)n=std::min(n,s.limit-write);
    if(n>capacity-(write-s.consumed.load())){
        s.lost+=n;s.state=-2;return -1;
    }
    auto pos=write%capacity,first=std::min(n,capacity-pos);
    std::memcpy(s.capture.data()+2*pos,t->buffer,2*first);
    if(n>first)std::memcpy(s.capture.data(),t->buffer+2*first,2*(n-first));
    s.queued=write+n;
    if(s.limit&&write+n==s.limit)s.state=2;
    return 0;
}
API int capture_read(Stream* s,uint8_t* data,int count) noexcept {
    auto read=s->consumed.load(),capacity=s->capture.size()/2;
    auto n=std::min<uint64_t>(count,s->queued.load()-read);
    auto pos=read%capacity,first=std::min(n,capacity-pos);
    if(first)std::memcpy(data,s->capture.data()+2*pos,2*first);
    if(n>first)std::memcpy(data+2*first,s->capture.data(),2*(n-first));
    s->consumed=read+n;
    return static_cast<int>(n);
}
API uint64_t capture_lost(Stream* s) noexcept {return s->lost.load();}
API void stream_mute(Stream* s,int mute) noexcept {s->muted.store(mute!=0);}

API int stream_append(Stream* s, const float* iq, int n, int64_t duration) noexcept {
    if(!s || !iq || n<=0 || n>1048576 || duration<=0) return -1;
    try {
        Segment clip{{},static_cast<uint64_t>(duration)};
        clip.bytes.resize(2ull*n);
        for(int i=0;i<n*2;i++){
            if(!std::isfinite(iq[i]) || std::abs(iq[i])>1.00001f) return -1;
            clip.bytes[i]=static_cast<int8_t>(std::nearbyint(iq[i]*127));
        }
        s->items.emplace_back(std::move(clip));
        return 0;
    } catch(...) {return -2;}
}

// Called by libusb. Only copy precomputed bytes here. Never block or allocate.
API int stream_fill(Transfer* transfer) noexcept {
    if(!transfer || !transfer->tx_ctx) return -1;
    auto& s=*static_cast<Stream*>(transfer->tx_ctx);
    transfer->valid_length=0;
    if(s.state.load()!=0) return -1;
    if(!transfer->buffer || transfer->buffer_length<2 || transfer->buffer_length%2 || s.items.empty()){
        s.state=-1;
        return -1;
    }
    uint64_t total=0;
    const bool muted=s.muted.load();
    const auto capacity=static_cast<uint64_t>(transfer->buffer_length/2);
    while(total<capacity){
        const auto& clip=s.items[s.index];
        const auto size=clip.bytes.size()/2;
        const auto pos=s.at%size;
        const auto count=std::min({capacity-total,clip.samples-s.at,size-pos});
        if(muted)std::memset(transfer->buffer+2*total,0,2*count);
        else std::memcpy(transfer->buffer+2*total,clip.bytes.data()+2*pos,2*count);
        s.at+=count;
        total+=count;
        if(s.at==clip.samples){
            s.at=0;
            if(++s.index==s.items.size()){
                s.index=0;
                if(s.cycles>0 && --s.cycles==0){s.state=1;break;}
            }
        }
    }
    transfer->valid_length=static_cast<int>(total*2);
    s.queued+=total;
    return 0;
}
API void stream_flush(void* ctx,int success) noexcept {
    auto s=static_cast<Stream*>(ctx);
    if(s) s->state=success && s->state.load()==1 ? 2 : -1;
}
API int stream_status(Stream* s,uint64_t* samples) noexcept {
    *samples=s->queued.load();
    return s->state.load();
}

API int stream_test() noexcept {
    Stream rx(0);rx.capture.resize(8);
    uint8_t in[]={1,2,3,4,5,6},read[8]{};
    Transfer block{nullptr,in,6,6,&rx,nullptr};
    if(capture_fill(&block)||capture_read(&rx,read,2)!=2||capture_fill(&block))return 11;
    if(capture_read(&rx,read,4)!=4||read[0]!=5||read[7]!=6)return 12;
    if(capture_fill(&block)||capture_fill(&block)!=-1||rx.lost!=3)return 13;
    Stream s(2);
    float a[]={1,-1,0,0},b[]={0.5f,0};
    if(stream_append(&s,a,2,3)||stream_append(&s,b,1,2))return 1;
    uint8_t out[24]{};
    Transfer t{nullptr,out,8,0,nullptr,&s};
    for(int i=0;i<3;i++){
        t.buffer=out+8*i;
        if(stream_fill(&t)!=0 || t.valid_length!=(i==2?4:8))return 2;
    }
    const uint8_t expected[]={127,129,0,0,127,129,64,0,64,0};
    if(std::memcmp(out,expected,10)||std::memcmp(out+10,expected,10))return 3;
    if(stream_fill(&t)==0||t.valid_length!=0||s.state!=1||s.queued!=10)return 4;
    stream_flush(&s,1);
    if(s.state!=2)return 5;
    Stream loop(0);
    if(stream_append(&loop,a,2,2))return 6;
    t.tx_ctx=&loop;
    if(stream_fill(&t)||stream_fill(&t)||loop.queued!=8||loop.state!=0)return 7;
    stream_mute(&loop,1);
    if(stream_fill(&t)||loop.queued!=12||std::any_of(t.buffer,t.buffer+8,[](auto v){return v!=0;}))return 9;
    stream_mute(&loop,0);
    if(stream_fill(&t)||t.buffer[0]!=127||loop.queued!=16)return 10;
    stream_flush(&loop,0);
    return loop.state==-1?0:8;
}
