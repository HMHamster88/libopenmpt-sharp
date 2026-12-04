// Dev-only native state probe for LibOpenMPTSharp parity work.
// Not part of the shipped library.
#include "stdafx.h"
#include "soundlib/Sndfile.h"
#include "FileReader.h"
#include "mpt/io_read/filecursor_memory.hpp"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cstdint>
#include <algorithm>
#include <vector>

namespace om = OpenMPT;

struct ProbeSnd : om::CSoundFile
{
	int GetPanMode() const { return static_cast<int>(m_PlayConfig.getPanningMode()); }
	int GetUseGlobalPreAmp() const { return m_PlayConfig.getUseGlobalPreAmp() ? 1 : 0; }
	int GetExtraAttenuation() const { return m_PlayConfig.getExtraSampleAttenuation(); }
	int GetNormalPreAmp() const { return static_cast<int>(m_PlayConfig.getNormalSamplePreAmp()); }
	void SetFt2Panning() { m_PlayConfig.setPanningMode(om::PanningMode::FT2Panning); }
	int SincAt(int i) const { return m_Resampler.gKaiserSinc[i]; }
	int D2At(int i) const { return m_Resampler.gDownsample2x[i]; }
	int D13At(int i) const { return m_Resampler.gDownsample13x[i]; }
	int SampleIndexOf(const om::ModSample *p) const { return p ? static_cast<int>(p - &Samples[0]) : 0; }
	int PitchVal(const om::ModChannel &c) const { return c.pModInstrument ? c.pModInstrument->PitchEnv.GetValueFromPosition((int)c.PitchEnv.nEnvPosition, 512, 64) : -999; }
	void SetSampleRate(int rate)
	{
		om::MixerSettings ms = m_MixerSettings;
		std::int32_t inUs = ms.GetVolumeRampUpMicroseconds();
		std::int32_t outUs = ms.GetVolumeRampDownMicroseconds();
		ms.gdwMixingFreq = rate;
		ms.SetVolumeRampUpMicroseconds(inUs);
		ms.SetVolumeRampDownMicroseconds(outUs);
		SetMixerSettings(ms);
	}
};

struct FloatWavTarget : om::IAudioTarget
{
	std::FILE *file = nullptr;
	float lastL = 0.0f;
	void WriteU32(uint32_t v) { std::fwrite(&v, 1, 4, file); }
	void WriteU16(uint16_t v) { std::fwrite(&v, 1, 2, file); }
	void WriteFrames(const om::mixsample_t *data, std::size_t frames, std::size_t channels)
	{
		for(std::size_t i = 0; i < frames * channels; i++)
		{
			float f = static_cast<float>(data[i]) * (1.0f / 134217728.0f);
			if(i == (frames - 1) * channels)
				lastL = f;
			std::fwrite(&f, 1, 4, file);
		}
	}
	void Process(mpt::audio_span_interleaved<om::MixSampleInt> buffer) override
	{
		WriteFrames(buffer.data(), buffer.size_frames(), buffer.size_channels());
	}
	void Process(mpt::audio_span_interleaved<om::MixSampleFloat> buffer) override {}
};

static void PrintChannel(const om::ModChannel &c, int chn)
{
	std::printf("ch%u period=%d pos=%lld len=%u loop=%u..%u flags=%08x vol=%d gvol=%u ivol=%u pan=%d rpan=%d inc=%lld left=%d right=%d newL=%d newR=%d ramp=%u lr=%d rr=%d rl=%d rr2=%d cmd=%u par=%u note=%u instr=%u filt=%d res=%d A0=%d B0=%d B1=%d HP=%d y0=%d,%d y1=%d,%d envpos=%u env=%d rvol=%d cvol=%d\n",
		(unsigned)chn, c.nPeriod, (long long)c.position.GetRaw(), (unsigned)c.nLength,
		(unsigned)c.nLoopStart, (unsigned)c.nLoopEnd, (unsigned)c.dwFlags, c.nVolume,
		(unsigned)c.nGlobalVol, (unsigned)c.nInsVol, c.nPan, c.nRealPan, (long long)c.increment.GetRaw(),
		c.leftVol, c.rightVol, c.newLeftVol, c.newRightVol, (unsigned)c.nRampLength,
		c.leftRamp, c.rightRamp, c.rampLeftVol, c.rampRightVol,
		(unsigned)c.rowCommand.command, (unsigned)c.rowCommand.param, (unsigned)c.rowCommand.note, (unsigned)c.rowCommand.instr,
		(int)c.nCutOff, (int)c.nResonance, (int)c.nFilter_A0, (int)c.nFilter_B0, (int)c.nFilter_B1, (int)c.nFilter_HP,
		(int)c.nFilter_Y[0][0], (int)c.nFilter_Y[0][1], (int)c.nFilter_Y[1][0], (int)c.nFilter_Y[1][1],
		(unsigned)c.VolEnv.nEnvPosition,
		(c.pModInstrument != nullptr) ? (int)c.pModInstrument->VolEnv.GetValueFromPosition((int)c.VolEnv.nEnvPosition, 256) : -1,
		c.nRealVolume, c.nCalcVolume);
	if(c.pModInstrument != nullptr)
	{
		std::printf("ENVNODES");
		for(std::size_t i = 0; i < c.pModInstrument->VolEnv.size(); i++)
			std::printf(" %u:%u", (unsigned)c.pModInstrument->VolEnv[i].tick, (unsigned)c.pModInstrument->VolEnv[i].value);
		std::printf(" sustain=%u,%u loop=%u,%u panpos=%u panval=%d penn=%u,%u ploop=%u,%u\n",
			(unsigned)c.pModInstrument->VolEnv.nSustainStart, (unsigned)c.pModInstrument->VolEnv.nSustainEnd,
			(unsigned)c.pModInstrument->VolEnv.nLoopStart, (unsigned)c.pModInstrument->VolEnv.nLoopEnd,
			(unsigned)c.PanEnv.nEnvPosition, (int)c.pModInstrument->PanEnv.GetValueFromPosition((int)c.PanEnv.nEnvPosition, 64),
			(unsigned)c.pModInstrument->PanEnv.nSustainStart, (unsigned)c.pModInstrument->PanEnv.nSustainEnd,
			(unsigned)c.pModInstrument->PanEnv.nLoopStart, (unsigned)c.pModInstrument->PanEnv.nLoopEnd);
	}
}

int main(int argc, char **argv)
{
	if(argc < 2)
	{
		std::fprintf(stderr, "usage: probe <module> [rows]\n");
		return 2;
	}
	int maxRows = argc > 2 ? std::atoi(argv[2]) : 8;
int chFilter = argc > 3 ? std::atoi(argv[3]) : -1;

	static ProbeSnd snd;
	{
		std::FILE *f = std::fopen(argv[1], "rb");
		if(!f)
		{
			std::fprintf(stderr, "cannot open %s\n", argv[1]);
			return 1;
		}
		std::fseek(f, 0, SEEK_END);
		long size = std::ftell(f);
		std::fseek(f, 0, SEEK_SET);
		std::vector<std::byte> data((size_t)size);
		if(size > 0 && std::fread(data.data(), 1, (size_t)size, f) != (size_t)size)
		{
			std::fclose(f);
			return 1;
		}
		std::fclose(f);
		auto cursor = ::mpt::IO::make_FileCursor<om::mpt::PathString>(::mpt::as_span(data));
		om::FileReader file(cursor);
		if(!snd.ReadS3M(file))
		{
			file.Rewind();
			if(!snd.ReadXM(file))
			{
				file.Rewind();
				if(!snd.ReadIT(file))
				{
					file.Rewind();
					if(!snd.ReadMOD(file))
					{
						std::fprintf(stderr, "cannot load %s\n", argv[1]);
						return 1;
					}
				}
			}
		}
	}
	snd.ResetPlayPos();
	snd.PrecomputeSampleLoops();
	{
		int probeRate = 48000;
		if(const char *e = std::getenv("PROBE_RATE"))
			probeRate = std::atoi(e);
		if(probeRate > 0 && probeRate != 48000)
			snd.SetSampleRate(probeRate);
	}
	snd.InitPlayer(true);

	if(argc > 3 && std::strcmp(argv[3], "sincdump") == 0)
	{
		const int n = argc > 4 ? std::atoi(argv[4]) : (8 * 4096);
		for(int i = 0; i < n; i++)
			std::printf("K %d %d\n", i, snd.SincAt(i));
		for(int i = 0; i < n; i++)
			std::printf("D2 %d %d\n", i, snd.D2At(i));
		for(int i = 0; i < n; i++)
			std::printf("D13 %d %d\n", i, snd.D13At(i));
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "insdump") == 0)
	{
		const int ii = argc > 4 ? std::atoi(argv[4]) : 1;
		const int ni = argc > 5 ? std::atoi(argv[5]) : 77;
		if(ii < 1 || ii > (int)snd.GetNumInstruments())
			return 1;
		const om::ModInstrument &ins = *snd.Instruments[ii];
		std::printf("INS %d notemap[%d]=%u keyboard[%d]=%u\n", ii, ni - 1, (unsigned)ins.NoteMap[ni - 1], ni - 1, (unsigned)ins.Keyboard[ni - 1]);
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "smpdump") == 0)
	{
		const int si = argc > 4 ? std::atoi(argv[4]) : 1;
		const int from = argc > 5 ? std::atoi(argv[5]) : 0;
		const int count = argc > 6 ? std::atoi(argv[6]) : 8;
		if(si < 1 || si > (int)snd.GetNumSamples())
			return 1;
		const om::ModSample &smp = snd.GetSample((om::SAMPLEINDEX)si);
		std::printf("SMP %d len=%u loop=%u..%u\n", si, (unsigned)smp.nLength, (unsigned)smp.nLoopStart, (unsigned)smp.nLoopEnd);
		for(int i = 0; i < count; i++)
		{
			int idx = from + i;
			int v = 0;
			if(idx >= 0 && (om::SmpLength)idx < smp.nLength)
				v = smp.uFlags[om::CHN_16BIT] ? smp.sample16()[idx] : (int)smp.sample8()[idx] << 8;
			std::printf("  [%d] = %d\n", idx, v);
		}
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "behaviour") == 0)
	{
		std::printf("FT2VolumeRamping=%d type=%d samples=%u instruments=%u\n",
			snd.m_playBehaviour[om::kFT2VolumeRamping] ? 1 : 0,
			(int)snd.GetType(), (unsigned)snd.GetNumSamples(), (unsigned)snd.GetNumInstruments());
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "padump") == 0)
	{
		const int si = argc > 4 ? std::atoi(argv[4]) : 1;
		const int from = argc > 5 ? std::atoi(argv[5]) : -8;
		const int to = argc > 6 ? std::atoi(argv[6]) : 8;
		if(si < 1 || si > (int)snd.GetNumSamples())
			return 1;
		const om::ModSample &smp = snd.GetSample((om::SAMPLEINDEX)si);
		const bool is16 = smp.GetElementarySampleSize() == 2;
		std::printf("PAD si=%d elem=%u len=%u\n", si, (unsigned)smp.GetElementarySampleSize(), (unsigned)smp.nLength);
		for(int i = from; i <= to; i++)
		{
			int v = is16 ? (int)smp.sample16()[i] : (int)smp.sample8()[i];
			std::printf("  [%d] = %d\n", i, v);
		}
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "posdump") == 0)
	{
		const int ch = argc > 4 ? std::atoi(argv[4]) : 0;
		const uint32_t start = argc > 5 ? (uint32_t)std::atoi(argv[5]) : 0;
		const uint32_t end = argc > 6 ? (uint32_t)std::atoi(argv[6]) : (start + 100);
		const uint32_t chunk = argc > 7 ? (uint32_t)std::atoi(argv[7]) : 1;
		const bool solo = argc > 8 && std::strcmp(argv[8], "solo") == 0;
		om::CResamplerSettings rs;
		rs.SrcMode = om::SRCMODE_SINC8LP;
		rs.gdWFIRCutoff = 0.97;
		snd.SetResamplerSettings(rs);
		snd.SetMixLevels(snd.GetMixLevels());
		if(solo)
		{
			for(om::CHANNELINDEX c = 0; c < om::MAX_CHANNELS; c++)
			{
				if((int)c != ch)
					snd.m_PlayState.Chn[c].dwFlags.set(om::CHN_MUTE);
			}
		}
		FloatWavTarget target;
		target.file = std::tmpfile();
		uint32_t f = 0;
		std::vector<uint32_t> marks;
		while(f < end)
		{
			uint32_t n = std::min<uint32_t>(chunk, end - f);
			if(f + n >= start)
			{
				const om::ModChannel &c = snd.m_PlayState.Chn[ch];
				std::printf("PRE f=%u pos=%lld row=%u tick=%u left=%d ramp=%u\n",
					(unsigned)(f + n), (long long)c.position.GetRaw(), (unsigned)snd.m_PlayState.m_nRow,
					(unsigned)snd.m_PlayState.m_nTickCount, c.leftVol, (unsigned)c.nRampLength);
			}
			if(snd.Read(n, target) == 0)
				break;
			f += n;
			if(f >= start)
			{
				const om::ModChannel &c = snd.m_PlayState.Chn[ch];
				std::printf("POS f=%u pos=%lld period=%d inc=%lld left=%d newL=%d ramp=%u row=%u tick=%u flags=%08x len=%u ls=%u le=%u vol=%u ivol=%u gvol=%u vp=%u vs=%u vd=%u vt=%u nofs=%d lofs=%d val=%.9f ofv=%u rlv=%d rrv=%d smp=%d pan=%d npan=%d c5=%d penv=%u pval=%d venv=%u vval=%d nnew=%u nnote=%u rnote=%u rins=%u rcmd=%u rpar=%u swap=%u\n",
					(unsigned)f, (long long)c.position.GetRaw(), c.nPeriod, (long long)c.increment.GetRaw(), c.leftVol, c.newLeftVol,
					(unsigned)c.nRampLength, (unsigned)snd.m_PlayState.m_nRow, (unsigned)snd.m_PlayState.m_nTickCount,
					(unsigned)c.dwFlags, (unsigned)c.nLength, (unsigned)c.nLoopStart, (unsigned)c.nLoopEnd,
					(unsigned)c.nVolume, (unsigned)c.nInsVol, (unsigned)c.nGlobalVol, (unsigned)c.nVibratoPos, (unsigned)c.nVibratoSpeed, (unsigned)c.nVibratoDepth, (unsigned)c.nVibratoType,
					(int)c.nROfs, (int)c.nLOfs, (double)target.lastL, (unsigned)c.nOldFineVolUpDown, (int)c.rampLeftVol, (int)c.rampRightVol,
					snd.SampleIndexOf(c.pModSample), (int)c.nRealPan, (int)c.nPan, (int)c.nC5Speed, (unsigned)c.PitchEnv.nEnvPosition, snd.PitchVal(c),
					(unsigned)c.VolEnv.nEnvPosition, (c.pModInstrument != nullptr ? (int)c.pModInstrument->VolEnv.GetValueFromPosition((int)c.VolEnv.nEnvPosition, 256) : -1),
					(unsigned)c.nNewNote, (unsigned)c.nNote,
					(unsigned)c.rowCommand.note, (unsigned)c.rowCommand.instr, (unsigned)c.rowCommand.command, (unsigned)c.rowCommand.param,
					(unsigned)c.swapSampleIndex);
			}
		}
		std::fclose(target.file);
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "render") == 0)
	{
		const double seconds = argc > 4 ? std::atof(argv[4]) : 20.0;
		const char *outPath = argc > 5 ? argv[5] : "render.wav";
		om::CResamplerSettings rs;
		rs.SrcMode = om::SRCMODE_SINC8LP;
		rs.gdWFIRCutoff = 0.97;
		snd.SetResamplerSettings(rs);
		snd.SetMixLevels(snd.GetMixLevels());
		FloatWavTarget target;
		target.file = std::fopen(outPath, "wb");
		if(!target.file)
			return 1;
		auto wu32 = [&](uint32_t v) { std::fwrite(&v, 1, 4, target.file); };
		auto wu16 = [&](uint16_t v) { std::fwrite(&v, 1, 2, target.file); };
		const uint32_t frames = (uint32_t)(seconds * 48000.0);
		const uint32_t dataBytes = frames * 2 * 4;
		std::fwrite("RIFF", 1, 4, target.file); wu32(36 + dataBytes); std::fwrite("WAVE", 1, 4, target.file);
		std::fwrite("fmt ", 1, 4, target.file); wu32(16); wu16(3); wu16(2); wu32(48000); wu32(48000 * 2 * 4); wu16(8); wu16(32);
		std::fwrite("data", 1, 4, target.file); wu32(dataBytes);
		uint32_t remaining = frames;
		while(remaining > 0)
		{
			uint32_t chunk = std::min<uint32_t>(remaining, 4096);
			if(snd.Read(chunk, target) == 0)
				break;
			remaining -= chunk;
		}
		std::fclose(target.file);
		return 0;
	}

	if(argc > 3 && std::strcmp(argv[3], "solo") == 0)
	{
		om::CResamplerSettings resamplerSettings;
		resamplerSettings.SrcMode = om::SRCMODE_SINC8LP;
		resamplerSettings.gdWFIRCutoff = 0.97;
		snd.SetResamplerSettings(resamplerSettings);
		snd.SetMixLevels(snd.GetMixLevels());
		const int soloChannel = argc > 4 ? std::atoi(argv[4]) : 0;
		const double seconds = argc > 5 ? std::atof(argv[5]) : 1.0;
		const char *outPath = argc > 6 ? argv[6] : "solo.wav";
		for(om::CHANNELINDEX ch = 0; ch < om::MAX_CHANNELS; ch++)
		{
			if((int)ch != soloChannel)
				snd.m_PlayState.Chn[ch].dwFlags.set(om::CHN_MUTE);
		}
		FloatWavTarget target;
		target.file = std::fopen(outPath, "wb");
		if(!target.file)
			return 1;
		auto wu32 = [&](uint32_t v) { std::fwrite(&v, 1, 4, target.file); };
		auto wu16 = [&](uint16_t v) { std::fwrite(&v, 1, 2, target.file); };
		const uint32_t frames = (uint32_t)(seconds * 48000.0);
		const uint32_t dataBytes = frames * 2 * 4;
		std::fwrite("RIFF", 1, 4, target.file); wu32(36 + dataBytes); std::fwrite("WAVE", 1, 4, target.file);
		std::fwrite("fmt ", 1, 4, target.file); wu32(16); wu16(3); wu16(2); wu32(48000); wu32(48000 * 2 * 4); wu16(8); wu16(32);
		std::fwrite("data", 1, 4, target.file); wu32(dataBytes);
		uint32_t remaining = frames;
		while(remaining > 0)
		{
			uint32_t chunk = std::min<uint32_t>(remaining, 4096);
			if(snd.Read(chunk, target) == 0)
				break;
			remaining -= chunk;
		}
		std::fclose(target.file);
		return 0;
	}

	if(snd.GetType() & om::MOD_TYPE_XM)
		snd.SetFt2Panning();

	std::printf("freq64=%f freq128=%f freq64e256=%f exfilter=%d\n", (double)snd.CutOffToFrequency(64, 0), (double)snd.CutOffToFrequency(128, 0), (double)snd.CutOffToFrequency(64, 256), snd.m_SongFlags[om::SONG_EXFILTERRANGE] ? 1 : 0);
	for(om::SAMPLEINDEX si = 1; si <= snd.GetNumSamples(); si++)
	{
		const om::ModSample &smp = snd.GetSample(si);
		if(!smp.HasSampleData())
			continue;
		const size_t bytes = smp.GetSampleSizeInBytes();
		const unsigned char *p = reinterpret_cast<const unsigned char *>(smp.sampleb());
		uint64_t h = 1469598103934665603ull;
		for(size_t bi = 0; bi < bytes; bi++)
		{
			h ^= p[bi];
			h *= 1099511628211ull;
		}
		std::printf("SMP %u len=%u bytes=%zu fnv=%016llx mid16=%d\n", (unsigned)si, (unsigned)smp.nLength, bytes, (unsigned long long)h,
			(smp.GetElementarySampleSize() > 1 && smp.nLength > 23436) ? (int)smp.sample16()[23436] : 0);
	}

	std::printf("type=%d preamp=%d mix=%d panmode=%d prepamp=%d att=%d npre=%d sep=%d speed=%u tempo=%u orders=%u patterns=%u samples=%u\n",
		(int)snd.GetType(), (int)snd.m_nSamplePreAmp, (int)snd.GetMixLevels(), snd.GetPanMode(), snd.GetUseGlobalPreAmp(), snd.GetExtraAttenuation(), snd.GetNormalPreAmp(), (int)snd.m_MixerSettings.m_nStereoSeparation, (unsigned)snd.GetMusicSpeed(), (unsigned)snd.GetMusicTempo().GetRaw(),
		(unsigned)snd.Order().GetLengthTailTrimmed(), (unsigned)snd.Patterns.GetNumPatterns(),
		(unsigned)snd.GetNumSamples());

	std::printf("mixfreq=%u tempofactor=%u spt=%u tempomode=%d rowsperbeat=%u\n", (unsigned)snd.m_MixerSettings.gdwMixingFreq, (unsigned)snd.m_nTempoFactor, (unsigned)snd.m_PlayState.m_nSamplesPerTick, (int)snd.m_nTempoMode, (unsigned)snd.m_PlayState.m_nCurrentRowsPerBeat);

	auto &ps = snd.m_PlayState;
	for(int tick = 0; tick < 200000; tick++)
	{
		if(!snd.ReadOneTick())
			break;
		if(chFilter >= 0)
		{
			std::printf("TICK row=%u tick=%u ", (unsigned)ps.m_nRow, (unsigned)ps.m_nTickCount);
			PrintChannel(ps.Chn[chFilter], chFilter);
		}
		if(ps.m_nTickCount == 0)
		{
			std::printf("ROW order=%u pat=%u row=%u speed=%u tempo=%u nextOrder=%u nextRow=%u spt=%u\n",
				(unsigned)ps.m_nCurrentOrder, (unsigned)ps.m_nPattern, (unsigned)ps.m_nRow,
				(unsigned)ps.m_nMusicSpeed, (unsigned)ps.m_nMusicTempo.GetRaw(),
				(unsigned)ps.m_nNextOrder, (unsigned)ps.m_nNextRow, (unsigned)ps.m_nSamplesPerTick);
			for(om::CHANNELINDEX ch = 0; ch < om::MAX_CHANNELS; ch++)
			{
				const om::ModChannel &c = ps.Chn[ch];
				if(c.nLength || c.nPeriod || c.rowCommand.IsNote() || c.rowCommand.command != om::CMD_NONE)
					PrintChannel(c, ch);
			}
			if((int)ps.m_nRow >= maxRows)
				break;
		}
	}
	return 0;
}













